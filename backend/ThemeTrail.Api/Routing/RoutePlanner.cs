namespace ThemeTrail.Api.Routing;

/// <summary>
/// Chooses and orders the stops of a walk from a start point within a time budget.
/// <para>
/// Point 0 is the start, points 1..n are the candidate places. The walk is open: it starts at the start point
/// and ends at the last place. Its time is the walking time plus <c>minutesPerStop</c> for every place.
/// </para>
/// <list type="number">
///   <item>Nearest neighbour: from the current point, add the nearest place not yet visited while the total
///   still fits the budget and fewer than <c>maxStops</c> places are chosen.</item>
///   <item>2-opt: reverse a part of the order whenever that makes the walk shorter, until no reversal helps.</item>
///   <item>A shorter walk may free time for another place: steps 1 and 2 repeat until nothing changes.</item>
/// </list>
/// Ties are broken by the lower index, so the same input always gives the same result.
/// </summary>
public static class RoutePlanner
{
    private const double Epsilon = 1e-6;

    /// <summary>Indexes (1..n) of the chosen places in visiting order; empty when not even one place fits.</summary>
    public static IReadOnlyList<int> Plan(double?[][] seconds, int budgetMinutes, int minutesPerStop, int maxStops)
    {
        ArgumentNullException.ThrowIfNull(seconds);
        var budgetSeconds = budgetMinutes * 60.0;
        var stopSeconds = minutesPerStop * 60.0;
        var order = new List<int>();

        while (true)
        {
            var added = Extend(seconds, order, budgetSeconds, stopSeconds, maxStops);
            var improved = TwoOpt(seconds, order);
            if (!added && !improved) return order;
        }
    }

    /// <summary>Walking seconds of an open walk from point 0 through the given order; null when a leg is unreachable.</summary>
    public static double? WalkingSeconds(double?[][] seconds, IReadOnlyList<int> order)
    {
        double total = 0;
        var previous = 0;
        foreach (var next in order)
        {
            if (seconds[previous][next] is not { } leg) return null;
            total += leg;
            previous = next;
        }
        return total;
    }

    private static bool Extend(double?[][] seconds, List<int> order, double budget, double stop, int maxStops)
    {
        var added = false;
        var walking = WalkingSeconds(seconds, order) ?? double.PositiveInfinity;

        while (order.Count < maxStops)
        {
            var current = order.Count == 0 ? 0 : order[^1];
            var best = -1;
            var bestLeg = double.PositiveInfinity;
            for (var candidate = 1; candidate < seconds.Length; candidate++)
            {
                if (order.Contains(candidate) || seconds[current][candidate] is not { } leg) continue;
                if (leg < bestLeg - Epsilon)
                {
                    best = candidate;
                    bestLeg = leg;
                }
            }

            // The nearest place does not fit, so no farther place fits either.
            if (best < 0 || walking + bestLeg + (order.Count + 1) * stop > budget + Epsilon) break;

            order.Add(best);
            walking += bestLeg;
            added = true;
        }

        return added;
    }

    private static bool TwoOpt(double?[][] seconds, List<int> order)
    {
        var improvedAny = false;
        var bestCost = WalkingSeconds(seconds, order) ?? double.PositiveInfinity;
        var improved = true;

        while (improved)
        {
            improved = false;
            for (var i = 0; i < order.Count - 1 && !improved; i++)
            {
                for (var j = i + 1; j < order.Count && !improved; j++)
                {
                    order.Reverse(i, j - i + 1);
                    var cost = WalkingSeconds(seconds, order) ?? double.PositiveInfinity;
                    if (cost < bestCost - Epsilon)
                    {
                        bestCost = cost;
                        improved = improvedAny = true;
                    }
                    else
                    {
                        order.Reverse(i, j - i + 1);
                    }
                }
            }
        }

        return improvedAny;
    }

    /// <summary>Straight-line (haversine) distance in meters.</summary>
    public static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusMeters = 6_371_000;
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * earthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>
    /// Approximate walking matrix from coordinates, used when the routing provider is unavailable: the straight
    /// line times 1.3 (streets are longer) at 80 m per minute, the same factors as the catalog importer.
    /// </summary>
    public static TravelMatrix EstimateMatrix(IReadOnlyList<RoutingStop> points, double detourFactor, double metersPerMinute)
    {
        var n = points.Count;
        var seconds = new double?[n][];
        var meters = new double?[n][];
        for (var i = 0; i < n; i++)
        {
            seconds[i] = new double?[n];
            meters[i] = new double?[n];
            for (var j = 0; j < n; j++)
            {
                var distance = i == j ? 0 : HaversineMeters(
                    points[i].Latitude, points[i].Longitude, points[j].Latitude, points[j].Longitude) * detourFactor;
                meters[i][j] = distance;
                seconds[i][j] = distance / metersPerMinute * 60;
            }
        }
        return new TravelMatrix(seconds, meters);
    }
}
