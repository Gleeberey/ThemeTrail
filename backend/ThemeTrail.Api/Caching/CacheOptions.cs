namespace ThemeTrail.Api.Caching;

/// <summary>
/// Cache settings. Caching is enabled only when <c>Redis:ConnectionString</c> is configured;
/// otherwise every request reads from the database exactly as before.
/// </summary>
public sealed class CacheOptions
{
    public const string RedisConnectionStringKey = "Redis:ConnectionString";

    /// <summary>Lifetime of a cached read result (<c>Cache:DefaultTtl</c>, e.g. "00:10:00").</summary>
    public TimeSpan DefaultTtl { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Timeout of a single Redis command; a slow Redis must not slow the API down (<c>Cache:CommandTimeoutMs</c>).</summary>
    public int CommandTimeoutMs { get; set; } = 250;

    /// <summary>Connect timeout of the (lazy, retried in background) Redis connection (<c>Cache:ConnectTimeoutMs</c>).</summary>
    public int ConnectTimeoutMs { get; set; } = 500;
}
