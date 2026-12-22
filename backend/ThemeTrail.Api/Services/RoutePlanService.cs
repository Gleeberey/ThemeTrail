using Microsoft.Extensions.Options;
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
/// <see cref="NeededMinutes"/> is the estimated time of the shortest one-place walk.
/// </summary>
public sealed record RoutePlanResult(
    RoutePlanStatus Status, RoutePlanDto? Plan = null, int? DistanceMeters = null, int? NeededMinutes = null);

public interface IRoutePlanService
{
    Task<RoutePlanResult> PlanAsync(RoutePlanRequestDto request, CancellationToken cancellationToken);
}

/// <summary>
/// Plans a walk from a start point. The candidates are the places of the city's routes of the chosen theme
/// (read from the cached catalog).
/// <list type="number">
///   <item><see cref="RoutePlanner"/> chooses and orders the places on walking times estimated from coordinates.</item>
///   <item>The real walking route through them comes from the OSRM foot profile; its times are reported.</item>
///   <item>When the real walking time differs from the estimate by more than 10 %, the estimate is scaled by that
///   ratio and the plan is made once more.</item>
///   <item>While the real total exceeds the budget by more than the tolerance, the last place is dropped.</item>
/// </list>
/// When the routing provider fails, the estimate is returned and marked approximate. The start point is not
/// stored, logged, traced or cached; at most four provider requests are made per plan.
/// </summary>
public sealed class RoutePlanService(
    IRouteService routes,
    ITravelPlanningProvider provider,
    IOptions<PlanningOptions> planningOptions,
    ILogger<RoutePlanService> logger) : IRoutePlanService
{
    private const double RecalibrationThreshold = 0.10;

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

        var estimate = RoutePlanner.EstimateMatrix(points, options.EstimateDetourFactor, options.EstimateMetersPerMinute);
        var order = Plan(estimate.Seconds, request.DurationMinutes);
        if (order.Count == 0)
        {
            var shortest = Enumerable.Range(1, candidates.Count).Min(i => estimate.Seconds[0][i]!.Value);
            return new RoutePlanResult(RoutePlanStatus.BudgetTooShort,
                NeededMinutes: (int)Math.Ceiling(shortest / 60) + options.MinutesPerStop);
        }

        ProviderRoute? route = null;
        try
        {
            route = await RouteAsync(points, order, cancellationToken);

            var estimated = RoutePlanner.WalkingSeconds(estimate.Seconds, order) ?? 0;
            var ratio = estimated > 0 ? route.DurationSeconds / estimated : 1;
            if (Math.Abs(ratio - 1) > RecalibrationThreshold)
            {
                var calibrated = Plan(Scale(estimate.Seconds, ratio), request.DurationMinutes);
                if (calibrated.Count > 0 && !calibrated.SequenceEqual(order))
                {
                    route = await RouteAsync(points, calibrated, cancellationToken);
                    order = calibrated;
                }
            }

            while (order.Count > 1 && TotalMinutes(route.DurationSeconds, order.Count) >
                   request.DurationMinutes + options.OverBudgetToleranceMinutes)
            {
                order = order.Take(order.Count - 1).ToList();
                route = await RouteAsync(points, order, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is RoutingUnavailableException or NoRouteFoundException)
        {
            // Keep the order chosen on the estimate and say that the times are approximate.
            logger.LogWarning("Walking route for the planned walk unavailable, using the estimate: {ErrorType}",
                ex.GetType().Name);
            route = null;
        }

        // Even the nearest place does not fit by the real walking time.
        if (route is not null &&
            TotalMinutes(route.DurationSeconds, order.Count) > request.DurationMinutes + options.OverBudgetToleranceMinutes)
        {
            return new RoutePlanResult(RoutePlanStatus.BudgetTooShort,
                NeededMinutes: TotalMinutes(route.DurationSeconds, order.Count));
        }

        var approximate = route is null;
        var stops = order
            .Select((index, i) =>
            {
                var previous = i == 0 ? 0 : order[i - 1];
                var seconds = route?.Legs[i].DurationSeconds ?? estimate.Seconds[previous][index]!.Value;
                var meters = route?.Legs[i].DistanceMeters ?? estimate.Meters[previous][index]!.Value;
                return new PlannedStopDto(i + 1, candidates[index - 1], (int)Math.Round(seconds), (int)Math.Round(meters));
            })
            .ToList();

        var walkingSeconds = route?.DurationSeconds ?? RoutePlanner.WalkingSeconds(estimate.Seconds, order)!.Value;
        var distanceMeters = route is null
            ? stops.Sum(s => s.DistanceMetersFromPrevious)
            : (int)Math.Round(route.DistanceMeters);
        var walkingMinutes = WalkingMinutes(walkingSeconds);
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
            options.MinutesPerStop, distanceMeters, approximate, notice, candidates.Count, stops,
            route?.Coordinates ?? [], OsrmRoutingClient.ProviderName, OsrmRoutingClient.Attribution));

        IReadOnlyList<int> Plan(double?[][] seconds, int budget) =>
            RoutePlanner.Plan(seconds, budget, options.MinutesPerStop, options.MaxStops);

        int TotalMinutes(double seconds, int count) => WalkingMinutes(seconds) + count * options.MinutesPerStop;
    }

    private static int WalkingMinutes(double seconds) => (int)Math.Ceiling(seconds / 60 - 1e-9);

    private Task<ProviderRoute> RouteAsync(
        List<RoutingStop> points, IReadOnlyList<int> order, CancellationToken cancellationToken) =>
        provider.GetWalkingRouteAsync([points[0], .. order.Select(i => points[i])], cancellationToken);

    private static double?[][] Scale(double?[][] seconds, double ratio) =>
        seconds.Select(row => row.Select(v => v * ratio).ToArray()).ToArray();
}
