using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Caching;

// Every cached entry is stored per content language ("...:lang:en").

public sealed class CachedCityService(ICityService inner, ICatalogCache cache, IContentLanguage? language = null) : ICityService
{
    private string Lang => (language ?? FixedContentLanguage.Base).Code;

    public async Task<IReadOnlyList<CityDto>> GetCitiesAsync(CancellationToken cancellationToken)
        => (await cache.GetOrCreateAsync(
            CacheScopes.Global, $"cities:lang:{Lang}", async ct => (IReadOnlyList<CityDto>?)await inner.GetCitiesAsync(ct), cancellationToken))!;
}

public sealed class CachedThemeService(IThemeService inner, ICatalogCache cache, IContentLanguage? language = null) : IThemeService
{
    private string Lang => (language ?? FixedContentLanguage.Base).Code;

    public async Task<IReadOnlyList<ThemeDto>> GetThemesAsync(CancellationToken cancellationToken)
        => (await cache.GetOrCreateAsync(
            CacheScopes.Global, $"themes:lang:{Lang}", async ct => (IReadOnlyList<ThemeDto>?)await inner.GetThemesAsync(ct), cancellationToken))!;

    public Task<ThemeDto?> GetThemeBySlugAsync(string slug, CancellationToken cancellationToken)
        => cache.GetOrCreateAsync(
            CacheScopes.Global, $"theme:{slug}:lang:{Lang}", ct => inner.GetThemeBySlugAsync(slug, ct), cancellationToken);
}

public sealed class CachedPlaceService(IPlaceService inner, ICatalogCache cache, IContentLanguage? language = null) : IPlaceService
{
    private string Lang => (language ?? FixedContentLanguage.Base).Code;

    public async Task<IReadOnlyList<PlaceDto>> GetPlacesAsync(int? cityId, CancellationToken cancellationToken)
        => (await cache.GetOrCreateAsync(
            cityId.HasValue ? CacheScopes.City(cityId.Value) : CacheScopes.Global,
            $"places:lang:{Lang}",
            async ct => (IReadOnlyList<PlaceDto>?)await inner.GetPlacesAsync(cityId, ct),
            cancellationToken))!;

    // Single places are cheap and not part of the hot path.
    public Task<PlaceDto?> GetPlaceByIdAsync(int id, CancellationToken cancellationToken)
        => inner.GetPlaceByIdAsync(id, cancellationToken);
}

public sealed class CachedRouteService(IRouteService inner, ICatalogCache cache, IContentLanguage? language = null) : IRouteService
{
    private string Lang => (language ?? FixedContentLanguage.Base).Code;

    public async Task<IReadOnlyList<RouteDto>> GetRoutesAsync(
        RouteQueryParameters parameters, CancellationToken cancellationToken)
    {
        // Free-text searches are unbounded in variety and rarely repeat: not worth caching.
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            return await inner.GetRoutesAsync(parameters, cancellationToken);
        }

        var scope = parameters.CityId.HasValue ? CacheScopes.City(parameters.CityId.Value) : CacheScopes.Global;
        var name = $"routes:t{parameters.ThemeId?.ToString() ?? "-"}:s{parameters.Sort}:lang:{Lang}";

        return (await cache.GetOrCreateAsync(
            scope, name, async ct => (IReadOnlyList<RouteDto>?)await inner.GetRoutesAsync(parameters, ct), cancellationToken))!;
    }

    // The city of a route is unknown before reading it, so details live in the global scope,
    // which every city invalidation also bumps.
    public Task<RouteDto?> GetRouteByIdAsync(int id, CancellationToken cancellationToken)
        => cache.GetOrCreateAsync(
            CacheScopes.Global, $"route:{id}:lang:{Lang}", ct => inner.GetRouteByIdAsync(id, ct), cancellationToken);
}
