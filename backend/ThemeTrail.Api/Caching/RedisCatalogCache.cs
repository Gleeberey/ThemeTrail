using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ThemeTrail.Api.Caching;

/// <summary>
/// Redis read-through cache.
/// Why StackExchange.Redis directly (not IDistributedCache / HybridCache): per-city invalidation needs
/// an atomic generation counter (INCR), and graceful degradation needs control over connection state;
/// neither abstraction exposes them, and the cache surface here is small.
///
/// Key layout: <c>tt:v1:{scope}:g{generation}:{name}</c>. The generation of a scope lives in
/// <c>tt:v1:gen:{scope}</c>; invalidation is one INCR (no KEYS/SCAN), old entries become unreachable and
/// expire by TTL. The generation keys must not be evicted (use a Redis eviction policy that spares them,
/// e.g. volatile-lru, which is why generation keys carry no TTL while entries always do).
/// </summary>
public sealed class RedisCatalogCache(
    IConnectionMultiplexer redis,
    IOptions<CacheOptions> options,
    ILogger<RedisCatalogCache> logger) : ICatalogCache
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan WarningInterval = TimeSpan.FromSeconds(30);

    private long _lastWarningTicks;

    public static string GenerationKey(string scope) => $"tt:v1:gen:{scope}";

    public static string EntryKey(string scope, long generation, string name) => $"tt:v1:{scope}:g{generation}:{name}";

    public async Task<T?> GetOrCreateAsync<T>(
        string scope,
        string name,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken,
        TimeSpan? timeToLive = null) where T : class
    {
        var tag = new KeyValuePair<string, object?>("cache.name", MetricName(name));
        string? key = null;

        try
        {
            EnsureConnected();
            var db = redis.GetDatabase();
            var generation = await ReadGenerationAsync(db, scope);
            key = EntryKey(scope, generation, name);

            var cached = await db.StringGetAsync(key);
            if (cached.HasValue)
            {
                var value = JsonSerializer.Deserialize<T>((byte[])cached!, Json);
                if (value is not null)
                {
                    CacheMetrics.Hits.Add(1, tag);
                    return value;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Redis down, slow, or a corrupt entry: serve from the database.
            CacheMetrics.Errors.Add(1, tag);
            LogDegraded(ex, "read");
            key = null;
        }

        CacheMetrics.Misses.Add(1, tag);
        var result = await factory(cancellationToken);

        if (result is not null && key is not null)
        {
            try
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(result, Json);
                await redis.GetDatabase().StringSetAsync(key, payload, timeToLive ?? options.Value.DefaultTtl);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                CacheMetrics.Errors.Add(1, tag);
                LogDegraded(ex, "write");
            }
        }

        return result;
    }

    public async Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken)
    {
        EnsureConnected();
        var db = redis.GetDatabase();
        await db.StringIncrementAsync(GenerationKey(CacheScopes.City(cityId)));
        await db.StringIncrementAsync(GenerationKey(CacheScopes.Global));
        CacheMetrics.Invalidations.Add(1);
    }

    private void EnsureConnected()
    {
        // While disconnected SE.Redis queues commands until they time out; fail at once instead.
        if (!redis.IsConnected)
        {
            throw new InvalidOperationException("Redis is not connected.");
        }
    }

    private static async Task<long> ReadGenerationAsync(IDatabase db, string scope)
    {
        var value = await db.StringGetAsync(GenerationKey(scope));
        return value.HasValue && value.TryParse(out long generation) ? generation : 0;
    }

    private static string MetricName(string name)
    {
        var separator = name.IndexOf(':');
        return separator < 0 ? name : name[..separator];
    }

    // A dead Redis would otherwise log one warning per request.
    private void LogDegraded(Exception exception, string operation)
    {
        var now = Stopwatch.GetTimestamp();
        var last = Interlocked.Read(ref _lastWarningTicks);
        if (last != 0 && Stopwatch.GetElapsedTime(last, now) < WarningInterval)
        {
            return;
        }

        Interlocked.Exchange(ref _lastWarningTicks, now);
        logger.LogWarning(
            exception,
            "Redis cache {Operation} failed; serving from the database (further warnings suppressed for {Seconds}s).",
            operation,
            (int)WarningInterval.TotalSeconds);
    }
}
