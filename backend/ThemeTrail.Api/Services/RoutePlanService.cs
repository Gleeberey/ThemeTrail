using Microsoft.Extensions.Options;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;

namespace ThemeTrail.Api.Services;

public enum RoutePlanStatus
{
    Planned,
    NoPlaces,
    StartTooFar,
    BudgetTooShort,
}

/// <summary>
/// Result of a planning request. For <see cref="RoutePlanStatus.StartTooFar"/>, <see cref="DistanceMeters"/> is
/// the straight line to the nearest place; for <see cref="RoutePlanStatus.BudgetTooShort"/>,
/// <see cref="NeededMinutes"/> is the time the shortest one-place walk needs.
/// </summary>
public sealed record RoutePlanResult(
    RoutePlanStatus Status, RoutePlanDto? Plan = null, int? DistanceMeters = null, int? NeededMinutes = null);

public interface IRoutePlanService
{
    Task<RoutePlanResult> PlanAsync(RoutePlanRequestDto request, CancellationToken cancellationToken);
}

/// <summary>Walking matrix between the candidate places of a city and theme (cached without the start point).</summary>
public sealed record PlaceMatrix(int[] PlaceIds, double?[][] Seconds, double?[][] Meters);

/// <summary>
/// Plans a walk from a start point: the candidates are the places of the city's routes of the chosen theme, the
/// walking times come from the OSRM foot matrix (one request per plan; the matrix between the places is cached
/// per city and theme, the start point never is), and <see cref="RoutePlanner"/> chooses and orders the stops.
/// </summary>
public sealed class RoutePlanService(
    IRouteService routes,
    ITravelPlanningProvider provider,
    ICatalogCache cache,
    IOptions<PlanningOptions> planningOptions,
    IOptions<RoutingOptions> routingOptions,
    ILogger<RoutePlanService> logger) : IRoutePlanService
{
    public static string MatrixCacheName(int themeId, IEnumerable<int> placeIds) =>
        $"plan-matrix:walking:theme:{themeId}:{string.Join('-', placeIds)}";

    public async Task<RoutePlanResult> PlanAsync(RoutePlanRequestDto request, CancellationToken cancellationToken)
    {
        var options = planningOptions.Value;
        var start = new RoutingStop(request.Start!.Latitude, request.Start.Longitude);

        var themeRoutes = await routes.GetRoutesAsync(
            new RouteQueryParameters { CityId = request.CityId, ThemeId = request.ThemeId }, cancellationToken);
        var candidates = themeRoutes
            .SelectMany(route => route.Places)
            .Where(place => place.Latitude is not null && place.Longitude is not null)
            .GroupBy(place => place.Id)
            .Select(group => group.First())
            .OrderBy(place => place.Id)
            .ToList();
        if (candidates.Count == 0) return new RoutePlanResult(RoutePlanStatus.NoPlaces);

        var points = new List<RoutingStop> { start };
        points.AddRange(candidates.Select(p => new RoutingStop((double)p.Latitude!.Value, (double)p.Longitude!.Value)));

        var nearest = points.Skip(1)
            .Min(p => RoutePlanner.HaversineMeters(start.Latitude, start.Longitude, p.Latitude, p.Longitude));
        if (nearest > options.MaxStartDistanceMeters)
            return new RoutePlanResult(RoutePlanStatus.StartTooFar, DistanceMeters: (int)Math.Round(nearest));

        var (matrix, approximate) = await GetMatrixAsync(request, candidates, points, cancellationToken);
        var order = RoutePlanner.Plan(matrix.Seconds, request.DurationMinutes, options.MinutesPerStop, options.MaxStops);

        if (order.Count == 0)
        {
            var shortest = Enumerable.Range(1, candidates.Count)
                .Select(i => matrix.Seconds[0][i])
                .Where(s => s is not null)
                .DefaultIfEmpty(null)
                .Min();
            return new RoutePlanResult(RoutePlanStatus.BudgetTooShort,
                NeededMinutes: shortest is { } s ? (int)Math.Ceiling(s / 60) + options.MinutesPerStop : null);
        }

        var stops = order
            .Select((index, i) =>
            {
                var previous = i == 0 ? 0 : order[i - 1];
                return new PlannedStopDto(
                    i + 1,
                    candidates[index - 1],
                    (int)Math.Round(matrix.Seconds[previous][index] ?? 0),
                    (int)Math.Round(matrix.Meters[previous][index] ?? 0));
            })
            .ToList();

        var walkingSeconds = RoutePlanner.WalkingSeconds(matrix.Seconds, order) ?? 0;
        var distanceMeters = stops.Sum(s => s.DistanceMetersFromPrevious);
        IReadOnlyList<double[]> coordinates = [];

        if (!approximate)
        {
            try
            {
                var route = await provider.GetWalkingRouteAsync(
                    [start, .. order.Select(i => points[i])], cancellationToken);
                coordinates = route.Coordinates;
                walkingSeconds = route.DurationSeconds;
                distanceMeters = (int)Math.Round(route.DistanceMeters);
                stops = stops
                    .Select((stop, i) => stop with
                    {
                        WalkingSecondsFromPrevious = (int)Math.Round(route.Legs[i].DurationSeconds),
                        DistanceMetersFromPrevious = (int)Math.Round(route.Legs[i].DistanceMeters),
                    })
                    .ToList();
            }
            catch (Exception ex) when (ex is RoutingUnavailableException or NoRouteFoundException)
            {
                // The plan stands on the matrix times; the map shows the stops without a line.
                logger.LogWarning("Planned walk line unavailable: {ErrorType}", ex.GetType().Name);
            }
        }

        var walkingMinutes = (int)Math.Ceiling(walkingSeconds / 60 - 1e-9);
        var stopMinutes = order.Count * options.MinutesPerStop;
        var totalMinutes = walkingMinutes + stopMinutes;
        string? notice = order.Count < Math.Min(candidates.Count, options.MaxStops)
            ? "places-left"
            : request.DurationMinutes - totalMinutes >= options.SpareTimeNoticeMinutes ? "time-left" : null;

        logger.LogInformation(
            "Planned a walk in city {CityId}, theme {ThemeId}: {Stops} of {Candidates} places, {TotalMinutes} of {BudgetMinutes} min, approximate {Approximate}",
            request.CityId, request.ThemeId, order.Count, candidates.Count, totalMinutes, request.DurationMinutes, approximate);

        return new RoutePlanResult(RoutePlanStatus.Planned, new RoutePlanDto(
            request.CityId, request.ThemeId, request.DurationMinutes, walkingMinutes, stopMinutes, totalMinutes,
            options.MinutesPerStop, distanceMeters, approximate, notice, candidates.Count, stops, coordinates,
            OsrmRoutingClient.ProviderName, OsrmRoutingClient.Attribution));
    }

    /// <summary>
    /// Full walking matrix (start + places). One provider request: the whole table when the matrix between the
    /// places is not cached yet (its place part is then cached), otherwise only the start row. Falls back to an
    /// estimate from coordinates when the provider fails.
    /// </summary>
    private async Task<(TravelMatrix Matrix, bool Approximate)> GetMatrixAsync(
        RoutePlanRequestDto request, IReadOnlyList<RoutePlaceDto> candidates, List<RoutingStop> points,
        CancellationToken cancellationToken)
    {
        var ids = candidates.Select(p => p.Id).ToArray();
        var scope = CacheScopes.City(request.CityId);
        var name = MatrixCacheName(request.ThemeId, ids);

        try
        {
            TravelMatrix? full = null;
            var places = await cache.GetOrCreateAsync(scope, name, async ct =>
            {
                full = await provider.GetWalkingMatrixAsync(points, firstRowOnly: false, ct);
                return new PlaceMatrix(ids, Sub(full.Seconds), Sub(full.Meters));
            }, cancellationToken, routingOptions.Value.CacheTtl);

            if (full is not null) return (full, false);

            var startRow = await provider.GetWalkingMatrixAsync(points, firstRowOnly: true, cancellationToken);
            return (Combine(startRow, places!), false);
        }
        catch (RoutingUnavailableException ex)
        {
            logger.LogWarning("Walking matrix unavailable, using an estimate: {Reason}", ex.Message);
            var options = planningOptions.Value;
            return (RoutePlanner.EstimateMatrix(points, options.EstimateDetourFactor, options.EstimateMetersPerMinute), true);
        }
    }

    /// <summary>The place part of a full matrix (without row and column 0, the start).</summary>
    private static double?[][] Sub(double?[][] matrix) => matrix.Skip(1).Select(row => row.Skip(1).ToArray()).ToArray();

    /// <summary>
    /// Full matrix from the start row and the cached place matrix. The times back to the start are never needed
    /// (the walk is open), so column 0 below the first row is left empty.
    /// </summary>
    private static TravelMatrix Combine(TravelMatrix startRow, PlaceMatrix places)
    {
        double?[][] Build(double?[] first, double?[][] rest) =>
            [first, .. rest.Select(row => (double?[])[null, .. row])];
        return new TravelMatrix(Build(startRow.Seconds[0], places.Seconds), Build(startRow.Meters[0], places.Meters));
    }
}
