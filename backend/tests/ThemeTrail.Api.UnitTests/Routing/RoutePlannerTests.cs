using ThemeTrail.Api.Routing;

namespace ThemeTrail.Api.UnitTests.Routing;

public class RoutePlannerTests
{
    /// <summary>Symmetric matrix in minutes (converted to seconds); row and column 0 are the start.</summary>
    private static double?[][] Minutes(params double?[][] rows) =>
        rows.Select(r => r.Select(v => v * 60).ToArray()).ToArray();

    // Start S and four places on a line: S - 1 (5 min) - 2 (5) - 3 (5) - 4 (5).
    private static readonly double?[][] Line = Minutes(
        [0, 5, 10, 15, 20],
        [5, 0, 5, 10, 15],
        [10, 5, 0, 5, 10],
        [15, 10, 5, 0, 5],
        [20, 15, 10, 5, 0]);

    [Fact]
    public void Plan_EnoughTime_VisitsAllPlacesNearestFirst()
    {
        var order = RoutePlanner.Plan(Line, budgetMinutes: 120, minutesPerStop: 10, maxStops: 6);

        Assert.Equal([1, 2, 3, 4], order);
        Assert.Equal(20 * 60, RoutePlanner.WalkingSeconds(Line, order));
    }

    [Theory]
    [InlineData(60, 4)]   // 4 places: 20 min walking + 40 min visits = 60
    [InlineData(59, 3)]
    [InlineData(40, 2)]   // 10 + 20 = 30; a 3rd needs 15 + 30 = 45
    [InlineData(15, 1)]   // 5 + 10
    public void Plan_LittleTime_TakesOnlyWhatFitsTheBudget(int budget, int minimumExpected)
    {
        var order = RoutePlanner.Plan(Line, budget, minutesPerStop: 10, maxStops: 6);

        Assert.True(order.Count >= minimumExpected);
        var total = RoutePlanner.WalkingSeconds(Line, order)!.Value / 60 + order.Count * 10.0;
        Assert.True(total <= budget, $"total {total} exceeds {budget}");
    }

    [Fact]
    public void Plan_BudgetTooShortForOnePlace_ReturnsNothing()
    {
        var order = RoutePlanner.Plan(Line, budgetMinutes: 14, minutesPerStop: 10, maxStops: 6);

        Assert.Empty(order);
    }

    [Fact]
    public void Plan_StopsAtMaxStops()
    {
        var order = RoutePlanner.Plan(Line, budgetMinutes: 180, minutesPerStop: 10, maxStops: 2);

        Assert.Equal([1, 2], order);
    }

    [Fact]
    public void Plan_FewerPlacesThanTarget_UsesAllOfThem()
    {
        var two = Minutes([0, 3, 4], [3, 0, 2], [4, 2, 0]);

        Assert.Equal([1, 2], RoutePlanner.Plan(two, 180, 10, 6));
    }

    [Fact]
    public void Plan_TwoOpt_ImprovesTheOrderLeftByNearestNeighbour()
    {
        // Nearest neighbour goes S-1-2-3 (2 + 1 + 6 = 9 min); reversing 1-2 gives S-2-1-3 (3 + 1 + 2 = 6 min).
        var matrix = Minutes(
            [0, 2, 3, 5],
            [2, 0, 1, 2],
            [3, 1, 0, 6],
            [5, 2, 6, 0]);

        var order = RoutePlanner.Plan(matrix, 180, 10, 6);

        Assert.Equal([2, 1, 3], order);
        Assert.Equal(6 * 60, RoutePlanner.WalkingSeconds(matrix, order));
    }

    [Fact]
    public void Plan_SameInput_AlwaysGivesTheSameOrder_TiesGoToTheLowerIndex()
    {
        // Places 1 and 2 are equally near the start.
        var matrix = Minutes([0, 5, 5, 9], [5, 0, 4, 4], [5, 4, 0, 4], [9, 4, 4, 0]);

        var first = RoutePlanner.Plan(matrix, 120, 10, 6);
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(first, RoutePlanner.Plan(matrix, 120, 10, 6));
        }
        Assert.Equal(1, first[0]);
    }

    [Fact]
    public void Plan_UnreachablePlace_IsNeverChosen()
    {
        var matrix = Minutes([0, 5, null], [5, 0, null], [null, null, 0]);

        Assert.Equal([1], RoutePlanner.Plan(matrix, 180, 10, 6));
    }

    [Fact]
    public void WalkingSeconds_UnreachableLeg_IsNull()
    {
        var matrix = Minutes([0, 5, null], [5, 0, null], [null, null, 0]);

        Assert.Null(RoutePlanner.WalkingSeconds(matrix, [1, 2]));
        Assert.Equal(0, RoutePlanner.WalkingSeconds(matrix, []));
    }

    [Fact]
    public void EstimateMatrix_UsesDetourFactorAndWalkingSpeed()
    {
        // 0.009 degrees of latitude ≈ 1000.8 m.
        var points = new List<RoutingStop> { new(54.000, 25.0), new(54.009, 25.0) };

        var matrix = RoutePlanner.EstimateMatrix(points, detourFactor: 1.3, metersPerMinute: 80);

        Assert.Equal(0, matrix.Meters[0][0]);
        Assert.InRange(matrix.Meters[0][1]!.Value, 1295, 1307);
        Assert.InRange(matrix.Seconds[0][1]!.Value, 1295 / 80.0 * 60, 1307 / 80.0 * 60);
        Assert.Equal(matrix.Seconds[0][1], matrix.Seconds[1][0]);
    }

    [Fact]
    public void HaversineMeters_OneDegreeOfLatitude_IsAbout111Km()
    {
        Assert.InRange(RoutePlanner.HaversineMeters(54, 25, 55, 25), 111_000, 111_400);
    }
}
