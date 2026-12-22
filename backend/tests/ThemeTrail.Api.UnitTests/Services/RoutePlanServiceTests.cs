using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Routing;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Services;

/// <summary>Cache that keeps values in memory, so the second call is a hit.</summary>
internal sealed class MemoryCache : ICatalogCache
{
    private readonly Dictionary<string, object> _values = [];

    public List<string> Keys { get; } = [];

    public async Task<T?> GetOrCreateAsync<T>(
        string scope, string name, Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken, TimeSpan? timeToLive = null) where T : class
    {
        var key = $"{scope}|{name}";
        Keys.Add(key);
        if (_values.TryGetValue(key, out var hit)) return (T)hit;
        var value = await factory(cancellationToken);
        if (value is not null) _values[key] = value;
        return value;
    }

    public Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken) => Task.CompletedTask;
}

public class RoutePlanServiceTests
{
    // Four places about 300-400 m apart in the centre of Vilnius.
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

    /// <summary>Matrix with the walking time proportional to the straight line (≈ 80 m/min).</summary>
    private static TravelMatrix Matrix(IReadOnlyList<RoutingStop> points, bool firstRowOnly)
    {
        var full = RoutePlanner.EstimateMatrix(points, 1.0, 80);
        return firstRowOnly ? new TravelMatrix([full.Seconds[0]], [full.Meters[0]]) : full;
    }

    private sealed class Fixture
    {
        public IRouteService Routes { get; } = Substitute.For<IRouteService>();
        public ITravelPlanningProvider Provider { get; } = Substitute.For<ITravelPlanningProvider>();
        public MemoryCache Cache { get; } = new();
        public PlanningOptions Options { get; } = new();
        public TestLogger<RoutePlanService> Logger { get; } = new();

        public RoutePlanService Service => new(
            Routes, Provider, Cache, Microsoft.Extensions.Options.Options.Create(Options),
            Microsoft.Extensions.Options.Options.Create(new RoutingOptions()), Logger);

        public Fixture(params RoutePlaceDto[] places)
        {
            Routes.GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>())
                .Returns([TestData.Route(5, 2, 1) with { Places = places }]);
            Provider.GetWalkingMatrixAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(call => Matrix((IReadOnlyList<RoutingStop>)call[0], (bool)call[1]));
            Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
                .Returns(call => OsrmSamples.ProviderRoute(((IReadOnlyList<RoutingStop>)call[0]).Count));
        }
    }

    [Fact]
    public async Task Plan_NormalCase_ReturnsAllPlacesWithinTheBudget_AndTheWalkingLine()
    {
        var f = new Fixture(Places);

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.Planned, result.Status);
        var plan = result.Plan!;
        Assert.Equal(4, plan.Stops.Count);
        Assert.Equal([1, 2, 3, 4], plan.Stops.Select(s => s.Order));
        Assert.Equal(4, plan.Stops.Select(s => s.Place.Id).Distinct().Count());
        Assert.Equal(40, plan.StopMinutes);
        Assert.Equal(10, plan.MinutesPerStop);
        Assert.Equal(plan.WalkingMinutes + plan.StopMinutes, plan.TotalMinutes);
        Assert.False(plan.Approximate);
        Assert.NotEmpty(plan.Coordinates);
        Assert.Equal(4, plan.CandidateCount);
        await f.Provider.Received(1).GetWalkingRouteAsync(
            Arg.Is<IReadOnlyList<RoutingStop>>(p => p.Count == 5 && p[0].Latitude == 54.6850), Arg.Any<CancellationToken>());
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
        await f.Provider.DidNotReceiveWithAnyArgs().GetWalkingMatrixAsync(default!, default, default);
    }

    [Fact]
    public async Task Plan_StartFarFromTheCity_ReturnsStartTooFar_WithTheDistance()
    {
        var f = new Fixture(Places);

        // Kaunas is about 90 km away.
        var result = await f.Service.PlanAsync(Request(120, 54.8985, 23.9036), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.StartTooFar, result.Status);
        Assert.InRange(result.DistanceMeters!.Value, 80_000, 100_000);
        await f.Provider.DidNotReceiveWithAnyArgs().GetWalkingMatrixAsync(default!, default, default);
    }

    [Fact]
    public async Task Plan_NoPlaceFitsTheBudget_ReturnsBudgetTooShort_WithTheNeededMinutes()
    {
        var f = new Fixture(Places);
        f.Options.MinutesPerStop = 60;

        // About 3 km from the places: 40 min walking + 60 min visit > 60 min.
        var result = await f.Service.PlanAsync(Request(60, 54.7120, 25.2860), CancellationToken.None);

        Assert.Equal(RoutePlanStatus.BudgetTooShort, result.Status);
        Assert.InRange(result.NeededMinutes!.Value, 90, 110);
    }

    [Fact]
    public async Task Plan_ProviderUnavailable_UsesTheEstimate_AndMarksItApproximate()
    {
        var f = new Fixture(Places);
        f.Provider.GetWalkingMatrixAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RoutingUnavailableException("down"));

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        var plan = result.Plan!;
        Assert.True(plan.Approximate);
        Assert.Equal(4, plan.Stops.Count);
        Assert.Empty(plan.Coordinates);
        Assert.All(plan.Stops, s => Assert.True(s.WalkingSecondsFromPrevious > 0));
        await f.Provider.DidNotReceiveWithAnyArgs().GetWalkingRouteAsync(default!, default);
    }

    [Fact]
    public async Task Plan_LineUnavailable_KeepsThePlanOnTheMatrixTimes()
    {
        var f = new Fixture(Places);
        f.Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RoutingUnavailableException("down"));

        var result = await f.Service.PlanAsync(Request(120), CancellationToken.None);

        Assert.False(result.Plan!.Approximate);
        Assert.Empty(result.Plan.Coordinates);
        Assert.Equal(4, result.Plan.Stops.Count);
    }

    [Fact]
    public async Task Plan_SameInput_GivesTheSameResult()
    {
        var f = new Fixture(Places);

        var first = (await f.Service.PlanAsync(Request(90), CancellationToken.None)).Plan!;
        var second = (await f.Service.PlanAsync(Request(90), CancellationToken.None)).Plan!;

        Assert.Equal(first.Stops.Select(s => s.Place.Id), second.Stops.Select(s => s.Place.Id));
        Assert.Equal(first.TotalMinutes, second.TotalMinutes);
    }

    [Fact]
    public async Task Plan_CachesOnlyThePlaceMatrix_AndAsksOneStartRowOnTheNextRequest()
    {
        var f = new Fixture(Places);

        await f.Service.PlanAsync(Request(120), CancellationToken.None);
        await f.Service.PlanAsync(Request(120, 54.6830, 25.2880), CancellationToken.None);

        Received.InOrder(() =>
        {
            f.Provider.GetWalkingMatrixAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), false, Arg.Any<CancellationToken>());
            f.Provider.GetWalkingMatrixAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), true, Arg.Any<CancellationToken>());
        });
        Assert.All(f.Cache.Keys, key => Assert.Equal("city:1|plan-matrix:walking:theme:2:11-12-13-14", key));
    }

    [Fact]
    public async Task Plan_NeverWritesTheStartCoordinatesToTheLog()
    {
        var f = new Fixture(Places);
        f.Provider.GetWalkingRouteAsync(Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RoutingUnavailableException("down"));

        await f.Service.PlanAsync(Request(120, 54.68513, 25.28617), CancellationToken.None);

        Assert.NotEmpty(f.Logger.Entries);
        Assert.DoesNotContain(f.Logger.Entries, e => e.Message.Contains("54.68") || e.Message.Contains("25.28"));
    }
}
