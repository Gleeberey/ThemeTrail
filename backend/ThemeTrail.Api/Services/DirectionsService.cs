using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;

namespace ThemeTrail.Api.Services;

public enum DirectionsLookupStatus
{
    Found,
    RouteNotFound,
    NotEnoughStops,
    NoRoute,
    PlaceNotFound,
    DifferentCities,
    MissingCoordinates,
}

public sealed record DirectionsLookup(
    DirectionsLookupStatus Status, DirectionsDto? Directions = null, int? PlaceId = null);

public interface IDirectionsService
{
    /// <exception cref="RoutingUnavailableException">The provider failed and nothing is cached.</exception>
    Task<DirectionsLookup> GetRouteDirectionsAsync(int routeId, TravelMode mode, CancellationToken cancellationToken);

    /// <summary>Directions through catalog places in the given visiting order (2 to 12 distinct ids).</summary>
    /// <exception cref="RoutingUnavailableException">The provider failed and nothing is cached.</exception>
    Task<DirectionsLookup> GetPlacesDirectionsAsync(
        IReadOnlyList<int> placeIds, TravelMode mode, CancellationToken cancellationToken);
}

/// <summary>Coordinates and city of a place, read without translations.</summary>
public sealed record PlaceLocation(int Id, int CityId, decimal? Latitude, decimal? Longitude);

public interface IPlaceLocationReader
{
    Task<IReadOnlyList<PlaceLocation>> GetAsync(IReadOnlyList<int> placeIds, CancellationToken cancellationToken);
}

public sealed class PlaceLocationReader(ThemeTrailDbContext context) : IPlaceLocationReader
{
    public async Task<IReadOnlyList<PlaceLocation>> GetAsync(
        IReadOnlyList<int> placeIds, CancellationToken cancellationToken) =>
        await context.Places
            .AsNoTracking()
            .Where(p => placeIds.Contains(p.Id))
            .Select(p => new PlaceLocation(p.Id, p.CityId, p.Latitude, p.Longitude))
            .ToListAsync(cancellationToken);
}

/// <summary>Parser of the <c>ids</c> query parameter of the places directions endpoint.</summary>
public static class PlaceIdList
{
    public const int MinCount = 2;
    public const int MaxCount = 12;

    public static bool TryParse(string? value, out IReadOnlyList<int> ids, out string error)
    {
        ids = [];
        var parts = (value ?? string.Empty).Split(',');
        var parsed = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) || id < 1)
            {
                error = "ids must be a comma-separated list of positive integers.";
                return false;
            }
            parsed.Add(id);
        }

        if (parsed.Count < MinCount || parsed.Count > MaxCount)
        {
            error = $"ids must contain from {MinCount} to {MaxCount} places.";
            return false;
        }

        if (parsed.Distinct().Count() != parsed.Count)
        {
            error = "ids must not contain duplicates.";
            return false;
        }

        ids = parsed;
        error = string.Empty;
        return true;
    }
}

/// <summary>
/// Directions through the stops of a catalog route for one travel mode. Stops come from the (cached) route,
/// the geometry from the routing provider; the result is cached per route and mode in the city's cache scope,
/// so a catalog update of the city also invalidates it, and modes never share an entry.
/// </summary>
public sealed class DirectionsService(
    IRouteService routes,
    IPlaceLocationReader locations,
    IRoutingProvider provider,
    ICatalogCache cache,
    IOptions<RoutingOptions> options,
    ILogger<DirectionsService> logger) : IDirectionsService
{
    public static string CacheName(TravelMode mode, int routeId) => $"directions:{mode.ToName()}:route:{routeId}";

    public static string PlacesCacheName(TravelMode mode, IReadOnlyList<int> placeIds) =>
        $"directions:{mode.ToName()}:places:{string.Join('-', placeIds)}";

    public async Task<DirectionsLookup> GetPlacesDirectionsAsync(
        IReadOnlyList<int> placeIds, TravelMode mode, CancellationToken cancellationToken)
    {
        var found = (await locations.GetAsync(placeIds, cancellationToken)).ToDictionary(p => p.Id);
        var missing = placeIds.FirstOrDefault(id => !found.ContainsKey(id));
        if (missing != 0) return new DirectionsLookup(DirectionsLookupStatus.PlaceNotFound, PlaceId: missing);

        var ordered = placeIds.Select(id => found[id]).ToList();
        if (ordered.Select(p => p.CityId).Distinct().Count() > 1)
            return new DirectionsLookup(DirectionsLookupStatus.DifferentCities);

        var noCoordinates = ordered.FirstOrDefault(p => p.Latitude is null || p.Longitude is null);
        if (noCoordinates is not null)
            return new DirectionsLookup(DirectionsLookupStatus.MissingCoordinates, PlaceId: noCoordinates.Id);

        try
        {
            var directions = await cache.GetOrCreateAsync(
                CacheScopes.City(ordered[0].CityId),
                PlacesCacheName(mode, placeIds),
                async ct =>
                {
                    var result = await provider.GetRouteAsync(
                        mode,
                        ordered.Select(p => new RoutingStop((double)p.Latitude!.Value, (double)p.Longitude!.Value)).ToList(),
                        ct);
                    logger.LogInformation(
                        "Computed {Mode} directions for {Places} custom places: {DistanceMeters} m",
                        mode.ToName(), placeIds.Count, (int)Math.Round(result.DistanceMeters));
                    return Map(null, mode, placeIds, 0, result, options.Value.WalkingApproachThresholdMeters);
                },
                cancellationToken,
                options.Value.CacheTtl);

            return new DirectionsLookup(DirectionsLookupStatus.Found, directions);
        }
        catch (NoRouteFoundException)
        {
            return new DirectionsLookup(DirectionsLookupStatus.NoRoute);
        }
    }

    public async Task<DirectionsLookup> GetRouteDirectionsAsync(
        int routeId, TravelMode mode, CancellationToken cancellationToken)
    {
        var route = await routes.GetRouteByIdAsync(routeId, cancellationToken);
        if (route is null) return new DirectionsLookup(DirectionsLookupStatus.RouteNotFound);

        var stops = route.Places
            .Where(p => p.Latitude is not null && p.Longitude is not null)
            .OrderBy(p => p.VisitOrder)
            .ToList();
        if (stops.Count < 2) return new DirectionsLookup(DirectionsLookupStatus.NotEnoughStops);

        try
        {
            var directions = await cache.GetOrCreateAsync(
                CacheScopes.City(route.CityId),
                CacheName(mode, routeId),
                async ct =>
                {
                    var result = await provider.GetRouteAsync(
                        mode,
                        stops.Select(p => new RoutingStop((double)p.Latitude!.Value, (double)p.Longitude!.Value)).ToList(),
                        ct);
                    logger.LogInformation(
                        "Computed {Mode} directions for route {RouteId}: {DistanceMeters} m, {Stops} stops",
                        mode.ToName(), routeId, (int)Math.Round(result.DistanceMeters), stops.Count);
                    return Map(routeId, mode, stops.Select(p => p.Id).ToList(), route.Places.Count - stops.Count,
                        result, options.Value.WalkingApproachThresholdMeters);
                },
                cancellationToken,
                options.Value.CacheTtl);

            return new DirectionsLookup(DirectionsLookupStatus.Found, directions);
        }
        catch (NoRouteFoundException)
        {
            return new DirectionsLookup(DirectionsLookupStatus.NoRoute);
        }
    }

    public static DirectionsDto Map(
        int? routeId, TravelMode mode, IReadOnlyList<int> placeIds, int skippedPlaces,
        ProviderRoute route, int walkingThresholdMeters)
    {
        var legs = route.Legs
            .Select((leg, i) => new DirectionsLegDto(
                placeIds[i], placeIds[i + 1], (int)Math.Round(leg.DistanceMeters), (int)Math.Round(leg.DurationSeconds)))
            .ToList();

        var stops = route.Waypoints
            .Select((w, i) =>
            {
                var walking = (int)Math.Round(w.SnapDistanceMeters);
                // On foot the network reaches the place itself; for bikes and cars a far snap means "walk the rest".
                var finishOnFoot = mode != TravelMode.Walking && walking > walkingThresholdMeters;
                return new DirectionsStopDto(placeIds[i], i + 1, [w.Latitude, w.Longitude], walking, finishOnFoot);
            })
            .ToList();

        return new DirectionsDto(
            routeId, mode.ToName(), (int)Math.Round(route.DistanceMeters), (int)Math.Round(route.DurationSeconds),
            route.Coordinates, legs, stops, skippedPlaces, TrafficAware: false,
            OsrmRoutingClient.ProviderName, OsrmRoutingClient.Attribution);
    }
}
