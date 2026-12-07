namespace ThemeTrail.Api.Caching;

/// <summary>Scope names; a scope is the unit of invalidation.</summary>
public static class CacheScopes
{
    /// <summary>Entries that are not tied to one city (cities, themes, route details, unfiltered lists).</summary>
    public const string Global = "global";

    public static string City(int cityId) => $"city:{cityId}";
}

/// <summary>Read-through cache for catalog reads.</summary>
public interface ICatalogCache
{
    /// <summary>
    /// Returns the cached value or runs <paramref name="factory"/> and caches its result.
    /// Never fails because of the cache: Redis errors fall through to the factory. A <c>null</c>
    /// result is not cached. Exceptions of the factory propagate.
    /// </summary>
    Task<T?> GetOrCreateAsync<T>(
        string scope,
        string name,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken) where T : class;

    /// <summary>
    /// Invalidates every entry of a city and of the global scope (which contains cross-city lists)
    /// by bumping their generation counters. Idempotent. Throws when Redis is unavailable, so a
    /// message consumer can retry.
    /// </summary>
    Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken);
}

/// <summary>Used when Redis is not configured: always reads from the source.</summary>
public sealed class NoCatalogCache : ICatalogCache
{
    public Task<T?> GetOrCreateAsync<T>(
        string scope,
        string name,
        Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken) where T : class
        => factory(cancellationToken);

    public Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken) => Task.CompletedTask;
}
