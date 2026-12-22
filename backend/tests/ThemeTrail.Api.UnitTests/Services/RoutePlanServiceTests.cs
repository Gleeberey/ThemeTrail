using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Services;

public class RoutePlanServiceTests
{
    // Four places about 300-700 m apart in the centre of Vilnius.
    private static RoutePlaceDto Place(int id, decimal lat, decimal lon) =>
        new(id, $"Place {id}", "Description", "Address", null, null, lat, lon, id, null, null, null);

    private static readonly RoutePlaceDto[] Places =
    [
        Place(11, 54.6858m, 25.2873m),
        Place(12, 54.6867m, 25.2905m),
        Place(13, 54.6812m, 25.2797m),
        Place(14, 54.6840m, 25.2850m),
    ];

    private static RoutePlanRequestDto Request(int minutes = 120, double lat = 54.6850, double lon = 25.2860) =>
        new() { CityId = 1, ThemeId = 2, DurationMinutes = minutes, Start = new PlanStartDto { Latitude = lat, Longitude = lon } };

    /// <summary>
    /// A walking route straight through the points: each leg is the straight line times <paramref name="factor"/>
    /// at 80 m per minute (factor 1.3 matches the estimate exactly).
    /// </summary>
    private static ProviderRoute RouteThrough(IReadOnlyList<RoutingStop> points, double factor)
    {
        var legs = points.Zip(points.Skip(1), (a, b) =>
        {
            var meters = RoutePlanner.HaversineMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude) * factor;
            return new ProviderLeg(meters, meters / 80 * 60);
        }).ToList();
        return new ProviderRoute(
            points.Select(p => new[] { p.Latitude, p.Longitude }).ToList(),
            legs.Sum(l => l.DistanceMeters), legs.Sum(l => l.DurationSeconds), legs,
            points.Select(p => new ProviderWaypoint(p.Latitude, p.Longitude, 3)).ToList());
    }

    private sealed class Fixture
    {
        public IRouteService Routes { get; } = Substitute.For<IRouteService>();
        public ITravelPlanningProvider Provider { get; } = Substitute.For<ITravelPlanningProvider>();
        public PlanningOptions Options { get; } = new();
        public TestLogger<RoutePlanService> Logger { get; } = new();
        public double Factor { get; set; } = 1.3;

        public RoutePlanService Service => new(
            Routes, Provider, Microsoft.Extensions.Options.Options.Create(Options), Logger);

        public Fixture(params RoutePlaceDto[] places)
        {
            Routes.GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>())
                .Returns([TestData.Route(5, 2, 1) with { Places = places }]);
            Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
                .Returns(call => RouteThrough((IReadOnlyList<RoutingStop>)call[0], Factor));
        }

        public void ProviderFails() =>
            Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
                .ThrowsAsync(new RoutingUnavailableException("down"));
    }

    [Fact]
    public async Task Plan_NormalCase_ReturnsAllPlacesWithinTheBudget_WithRealWalkingTimesAndTheLine()
    {
        var f = new Fixture(Places);

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.Planned, result.Status);
        var plan = result.Plan!;
        Assert.Equal([1, 2, 3, 4], plan.Stops.Select(s => s.Order));
        Assert.Equal(4, plan.Stops.Select(s => s.Place.Id).Distinct().Count());
        Assert.Equal(40, plan.StopMinutes);
        Assert.Equal(10, plan.MinutesPerStop);
        Assert.Equal(plan.WalkingMinutes + plan.StopMinutes, plan.TotalMinutes);
        Assert.False(plan.Approximate);
        Assert.Equal(5, plan.Coordinates.Count);
        Assert.Equal(4, plan.CandidateCount);
        Assert.InRange(plan.Stops.Sum(s => s.DistanceMetersFromPrevious) - plan.DistanceMeters, -4, 4);
        await f.Provider.Received(1).GetWalkingRouteAsync(
            Arg.Is<IReadOnlyList<RoutingStop>>(p => p.Count == 5 && Math.Abs(p[0].Latitude - 54.6850) < 1e-9), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Plan_FirstPlaceIsTheNearestToTheStart()
    {
        var f = new Fixture(Places);

        // Start next to place 13.
        var result = await f.Service.PlanAsync(Request(120, 54.6813, 25.2798), CancellationToken.None);

        Assert.Equal(13, result.Plan!.Stops[0].Place.Id);
    }

    [Fact]
    public async Task Plan_LittleTime_TakesFewerPlaces_AndSaysSomeAreLeft()
    {
        var f = new Fixture(Places);
        f.Options.MinutesPerStop = 25;

        var result = await f.Service.PlanAsync(Request(60), CancellationToken.None);

        var plan = result.Plan!;
        Assert.Equal(2, plan.Stops.Count);
        Assert.Equal("places-left", plan.Notice);
        Assert.True(plan.TotalMinutes <= 60 + 10);
    }

    [Fact]
    public async Task Plan_MuchTimeLeft_SaysSo()
    {
        var f = new Fixture(Places[0], Places[1]);

        var result = await f.Service.PlanAsync(Request(180), CancellationToken.None);

        Assert.Equal("time-left", result.Plan!.Notice);
        Assert.Equal(2, result.Plan.Stops.Count);
    }

    [Fact]
    public async Task Plan_NoPlacesOfTheTheme_ReturnsNoPlaces_WithoutAskingTheProvider()
    {
        var f = new Fixture(Place(20, 54.68m, 25.28m) with { Latitude = null });

        var result = await f.Service.PlanAsync(Request(), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.NoPlaces, result.Status);
        await f.Provider.DidNotReceiveWithAnyArgs().GetWalkingRouteAsync(default!, default);
    }

    [Fact]
    public async Task Plan_StartFarFromTheCity_ReturnsStartTooFar_WithTheDistance()
    {
        var f = new Fixture(Places);

        // Kaunas is about 90 km away.
        var result = await f.Service.PlanAsync(Request(120, 54.8985, 23.9036), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.StartTooFar, result.Status);
        Assert.InRange(result.DistanceMeters!.Value, 80_000, 100_000);
        await f.Provider.DidNotReceiveWithAnyArgs().GetWalkingRouteAsync(default!, default);
    }

    [Fact]
    public async Task Plan_NoPlaceFitsTheEstimate_ReturnsBudgetTooShort_WithTheNeededMinutes()
    {
        var f = new Fixture(Places);
        f.Options.MinutesPerStop = 60;

        // About 3 km from the places: about 50 min walking + 60 min visit > 60 min.
        var result = await f.Service.PlanAsync(Request(60, 54.7120, 25.2860), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.BudgetTooShort, result.Status);
        Assert.InRange(result.NeededMinutes!.Value, 100, 125);
    }

    [Fact]
    public async Task Plan_NoPlaceFitsTheRealWalkingTime_ReturnsBudgetTooShort()
    {
        var f = new Fixture(Places);
        f.Options.MinutesPerStop = 50;
        f.Factor = 39;   // Real walking takes thirty times the estimate.

        var result = await f.Service.PlanAsync(Request(60), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.BudgetTooShort, result.Status);
        Assert.True(result.NeededMinutes > 70);
    }

    [Fact]
    public async Task Plan_RealWalkingSlowerThanTheEstimate_PlansAgainAndStaysWithinTheBudget()
    {
        var f = new Fixture(Places);
        f.Factor = 3.9;   // Real walking takes three times the estimate.

        var result = await f.Service.PlanAsync(Request(60), CancellationToken.None);

        var plan = result.Plan!;
        Assert.False(plan.Approximate);
        Assert.True(plan.TotalMinutes <= 60 + 10, $"total {plan.TotalMinutes}");
        Assert.True(plan.Stops.Count < 4);
        await f.Provider.ReceivedWithAnyArgs(2).GetWalkingRouteAsync(default!, default);
    }

    [Fact]
    public async Task Plan_RealTimeOverTheTolerance_DropsTheLastPlace()
    {
        var f = new Fixture(Places);
        f.Options.OverBudgetToleranceMinutes = 0;
        f.Factor = 1.40;   // Within the recalibration threshold, so only the drop rule applies.

        var budget = 54;
        var result = await f.Service.PlanAsync(Request(budget), CancellationToken.None);

        Assert.True(result.Plan!.TotalMinutes <= budget);
    }

    [Fact]
    public async Task Plan_ProviderUnavailable_UsesTheEstimate_AndMarksItApproximate()
    {
        var f = new Fixture(Places);
        f.ProviderFails();

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        var plan = result.Plan!;
        Assert.True(plan.Approximate);
        Assert.Equal(4, plan.Stops.Count);
        Assert.Empty(plan.Coordinates);
        Assert.All(plan.Stops, s => Assert.True(s.WalkingSecondsFromPrevious > 0));
        Assert.True(plan.TotalMinutes <= 120);
    }

    [Fact]
    public async Task Plan_NoWalkingRoute_UsesTheEstimate()
    {
        var f = new Fixture(Places);
        f.Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new NoRouteFoundException("none"));

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        Assert.True(result.Plan!.Approximate);
    }

    [Fact]
    public async Task Plan_SameInput_GivesTheSameResult()
    {
        var f = new Fixture(Places);

        var first = (await f.Service.PlanAsync(Request(90), CancellationToken.None)).Plan!;
        var second = (await f.Service.PlanAsync(Request(90), CancellationToken.None)).Plan!;

        Assert.Equal(first.Stops.Select(s => s.Place.Id), second.Stops.Select(s => s.Place.Id));
        Assert.Equal(first.TotalMinutes, second.TotalMinutes);
        Assert.Equal(first.DistanceMeters, second.DistanceMeters);
    }

    [Fact]
    public async Task Plan_NeverWritesTheStartCoordinatesToTheLog()
    {
        var f = new Fixture(Places);
        f.ProviderFails();

        await f.Service.PlanAsync(Request(120, 54.68513, 25.28617), CancellationToken.None);

        Assert.NotEmpty(f.Logger.Entries);
        Assert.DoesNotContain(f.Logger.Entries, e => e.Message.Contains("54.68") || e.Message.Contains("25.28"));
    }
}
