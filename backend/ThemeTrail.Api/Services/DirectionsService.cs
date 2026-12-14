using Microsoft.Extensions.Options;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;

namespace ThemeTrail.Api.Services;

public enum DirectionsLookupStatus
{
    Found,
    RouteNotFound,
    NotEnoughStops,
    NoRoute,
}

public sealed record DirectionsLookup(DirectionsLookupStatus Status, DirectionsDto? Directions = null);

public interface IDirectionsService
{
    /// <exception cref="RoutingUnavailableException">The provider failed and nothing is cached.</exception>
    Task<DirectionsLookup> GetRouteDirectionsAsync(int routeId, TravelMode mode, CancellationToken cancellationToken);
}

/// <summary>
/// Directions through the stops of a catalog route for one travel mode. Stops come from the (cached) route,
/// the geometry from the routing provider; the result is cached per route and mode in the city's cache scope,
/// so a catalog update of the city also invalidates it, and modes never share an entry.
/// </summary>
public sealed class DirectionsService(
    IRouteService routes,
    IRoutingProvider provider,
    ICatalogCache cache,
    IOptions<RoutingOptions> options,
    ILogger<DirectionsService> logger) : IDirectionsService
{
    public static string CacheName(TravelMode mode, int routeId) => $"directions:{mode.ToName()}:route:{routeId}";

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
        int routeId, TravelMode mode, IReadOnlyList<int> placeIds, int skippedPlaces,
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
