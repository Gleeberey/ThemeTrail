using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StackExchange.Redis;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Caching;

public class RedisCatalogCacheTests
{
    private sealed record Item(int Id, string Name);

    private readonly IConnectionMultiplexer _redis = Substitute.For<IConnectionMultiplexer>();
    private readonly IDatabase _db = Substitute.For<IDatabase>();
    private readonly TestLogger<RedisCatalogCache> _logger = new();
    private readonly RedisCatalogCache _cache;

    public RedisCatalogCacheTests()
    {
        _redis.IsConnected.Returns(true);
        _redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(_db);
        _db.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(RedisValue.Null);
        _cache = new RedisCatalogCache(
            _redis, Options.Create(new CacheOptions { DefaultTtl = TimeSpan.FromMinutes(3) }), _logger);
    }

    private static Func<CancellationToken, Task<Item?>> Factory(Item? result, Action? onCall = null)
        => _ =>
        {
            onCall?.Invoke();
            return Task.FromResult(result);
        };

    private object[] SetCallArguments()
        => _db.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IDatabaseAsync.StringSetAsync))
            .Select(call => call.GetArguments().Select(a => a!).ToArray())
            .Single();

    [Fact]
    public void Keys_AreVersionedAndNamespacedPerScope()
    {
        Assert.Equal("tt:v1:gen:city:7", RedisCatalogCache.GenerationKey(CacheScopes.City(7)));
        Assert.Equal("tt:v1:city:7:g4:routes:t-:sid", RedisCatalogCache.EntryKey(CacheScopes.City(7), 4, "routes:t-:sid"));
        Assert.Equal("tt:v1:global:g0:cities", RedisCatalogCache.EntryKey(CacheScopes.Global, 0, "cities"));
    }

    [Fact]
    public async Task Miss_RunsFactory_AndStoresResultUnderCurrentGeneration_WithTtl()
    {
        _db.StringGetAsync("tt:v1:gen:city:7", Arg.Any<CommandFlags>()).Returns((RedisValue)"5");
        var calls = 0;

        var result = await _cache.GetOrCreateAsync(
            CacheScopes.City(7), "routes", Factory(new Item(1, "a"), () => calls++), CancellationToken.None);

        Assert.Equal(new Item(1, "a"), result);
        Assert.Equal(1, calls);
        var set = SetCallArguments();
        Assert.Equal((RedisKey)"tt:v1:city:7:g5:routes", (RedisKey)set[0]);
        Assert.Equal("EX 180", set[2].ToString());
        Assert.Equal(new Item(1, "a"), JsonSerializer.Deserialize<Item>(((RedisValue)set[1]).Box() is byte[] stored ? stored : [], new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    [Fact]
    public async Task Hit_ReturnsCachedValue_WithoutRunningFactory()
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new Item(2, "cached"), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        _db.StringGetAsync("tt:v1:global:g0:cities", Arg.Any<CommandFlags>()).Returns((RedisValue)payload);
        var calls = 0;

        var result = await _cache.GetOrCreateAsync(
            CacheScopes.Global, "cities", Factory(new Item(9, "db"), () => calls++), CancellationToken.None);

        Assert.Equal(new Item(2, "cached"), result);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task NullResult_IsNotCached()
    {
        var result = await _cache.GetOrCreateAsync(CacheScopes.Global, "route:1", Factory(null), CancellationToken.None);

        Assert.Null(result);
        Assert.DoesNotContain(_db.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IDatabaseAsync.StringSetAsync));
    }

    [Fact]
    public async Task CorruptEntry_FallsBackToFactory()
    {
        _db.StringGetAsync("tt:v1:global:g0:x", Arg.Any<CommandFlags>()).Returns((RedisValue)"{not json"u8.ToArray());

        var result = await _cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(3, "db")), CancellationToken.None);

        Assert.Equal(new Item(3, "db"), result);
    }

    [Fact]
    public async Task Disconnected_ServesFromFactory_WithoutTouchingRedis_AndWarns()
    {
        _redis.IsConnected.Returns(false);

        var result = await _cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(4, "db")), CancellationToken.None);

        Assert.Equal(new Item(4, "db"), result);
        Assert.Empty(_db.ReceivedCalls());
        Assert.Single(_logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task RedisFailureOnRead_FallsThroughToFactory_AndLogsOneWarning()
    {
        _db.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .ThrowsAsync(new RedisException("slow"));

        var first = await _cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(5, "db")), CancellationToken.None);
        var second = await _cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(5, "db")), CancellationToken.None);

        Assert.Equal(new Item(5, "db"), first);
        Assert.Equal(new Item(5, "db"), second);
        // Warnings are throttled so a dead Redis cannot flood the log.
        Assert.Single(_logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task RedisFailureOnWrite_StillReturnsResult()
    {
        _db.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>())
            .ThrowsAsync(new RedisException("gone"));

        var result = await _cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(6, "db")), CancellationToken.None);

        Assert.Equal(new Item(6, "db"), result);
    }

    [Fact]
    public async Task FactoryException_Propagates()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _cache.GetOrCreateAsync<Item>(
            CacheScopes.Global, "x", _ => throw new InvalidOperationException("db down"), CancellationToken.None));
    }

    [Fact]
    public async Task Metrics_CountHitsMissesAndErrors()
    {
        var counts = new Dictionary<string, long>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == CacheMetrics.MeterName) l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            // The listener is process wide: count only this test's cache name.
            if (tags.ToArray().Any(t => t.Key == "cache.name" && (string?)t.Value == "metrics-test"))
                lock (counts) counts[instrument.Name] = counts.GetValueOrDefault(instrument.Name) + value;
        });
        listener.Start();

        await _cache.GetOrCreateAsync(CacheScopes.Global, "metrics-test", Factory(new Item(1, "a")), CancellationToken.None);
        _db.StringGetAsync("tt:v1:global:g0:metrics-test", Arg.Any<CommandFlags>())
            .Returns((RedisValue)JsonSerializer.SerializeToUtf8Bytes(new Item(1, "a"), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        await _cache.GetOrCreateAsync(CacheScopes.Global, "metrics-test", Factory(new Item(1, "a")), CancellationToken.None);
        _redis.IsConnected.Returns(false);
        await _cache.GetOrCreateAsync(CacheScopes.Global, "metrics-test", Factory(new Item(1, "a")), CancellationToken.None);

        Assert.Equal(1, counts["themetrail.cache.hits"]);
        Assert.Equal(2, counts["themetrail.cache.misses"]);
        Assert.Equal(1, counts["themetrail.cache.errors"]);
    }

    [Fact]
    public async Task InvalidateCity_BumpsCityAndGlobalGenerations()
    {
        await _cache.InvalidateCityAsync(7, CancellationToken.None);

        await _db.Received(1).StringIncrementAsync("tt:v1:gen:city:7", Arg.Any<long>(), Arg.Any<CommandFlags>());
        await _db.Received(1).StringIncrementAsync("tt:v1:gen:global", Arg.Any<long>(), Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task InvalidateCity_ThrowsWhenRedisIsUnavailable_SoTheConsumerCanRetry()
    {
        _redis.IsConnected.Returns(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _cache.InvalidateCityAsync(7, CancellationToken.None));
    }

    [Fact]
    public async Task NoCatalogCache_AlwaysCallsFactory()
    {
        var cache = new NoCatalogCache();
        var calls = 0;

        await cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(1, "a"), () => calls++), CancellationToken.None);
        await cache.GetOrCreateAsync(CacheScopes.Global, "x", Factory(new Item(1, "a"), () => calls++), CancellationToken.None);
        await cache.InvalidateCityAsync(1, CancellationToken.None);

        Assert.Equal(2, calls);
    }
}
