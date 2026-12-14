using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Routing;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Services;

/// <summary>Cache that runs the factory every time and remembers where the value would be stored.</summary>
internal sealed class RecordingCache : ICatalogCache
{
    public List<(string Scope, string Name, TimeSpan? Ttl)> Calls { get; } = [];

    public Task<T?> GetOrCreateAsync<T>(
        string scope, string name, Func<CancellationToken, Task<T?>> factory,
        CancellationToken cancellationToken, TimeSpan? timeToLive = null) where T : class
    {
        Calls.Add((scope, name, timeToLive));
        return factory(cancellationToken);
    }

    public Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken) => Task.CompletedTask;
}

public class DirectionsServiceTests
{
    private static RoutePlaceDto Place(int id, int order, bool coordinates = true) =>
        new(id, $"Place {id}", "Description", "Address", null, null,
            coordinates ? 54.68m + id / 1000m : null, coordinates ? 25.28m + id / 1000m : null, order, null, null, null);

    private static RouteDto Route(int id, int cityId, params RoutePlaceDto[] places) =>
        TestData.Route(id, 1, cityId) with { Places = places };

    private sealed class Fixture
    {
        public IRouteService Routes { get; } = Substitute.For<IRouteService>();
        public IPlaceLocationReader Locations { get; } = Substitute.For<IPlaceLocationReader>();
        public IRoutingProvider Provider { get; } = Substitute.For<IRoutingProvider>();
        public RecordingCache Cache { get; } = new();
        public RoutingOptions Options { get; } = new() { WalkingApproachThresholdMeters = 50, CacheTtl = TimeSpan.FromHours(5) };

        public DirectionsService Service => new(
            Routes, Locations, Provider, Cache, Microsoft.Extensions.Options.Options.Create(Options), new TestLogger<DirectionsService>());

        public Fixture WithRoute(RouteDto? route)
        {
            Routes.GetRouteByIdAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(route);
            return this;
        }

        public Fixture ProviderReturnsSnap(double snap)
        {
            Provider.GetRouteAsync(Arg.Any<TravelMode>(), Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
                .Returns(call => OsrmSamples.ProviderRoute(((IReadOnlyList<RoutingStop>)call[1]).Count, snap));
            return this;
        }
    }

    [Fact]
    public async Task Directions_UnknownRoute_ReturnsRouteNotFound_WithoutAskingTheProvider()
    {
        var f = new Fixture().WithRoute(null);

        var lookup = await f.Service.GetRouteDirectionsAsync(999, TravelMode.Walking, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.RouteNotFound, lookup.Status);
        Assert.Null(lookup.Directions);
        await f.Provider.DidNotReceiveWithAnyArgs().GetRouteAsync(default, default!, default);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Directions_LessThanTwoPlacesWithCoordinates_ReturnsNotEnoughStops(int withCoordinates)
    {
        var places = Enumerable.Range(1, withCoordinates).Select(i => Place(i, i))
            .Append(Place(50, 9, coordinates: false)).ToArray();
        var f = new Fixture().WithRoute(Route(7, 1, places));

        var lookup = await f.Service.GetRouteDirectionsAsync(7, TravelMode.Walking, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.NotEnoughStops, lookup.Status);
        Assert.Empty(f.Cache.Calls);
        await f.Provider.DidNotReceiveWithAnyArgs().GetRouteAsync(default, default!, default);
    }

    [Fact]
    public async Task Directions_SendsStopsInVisitOrder_SkipsPlacesWithoutCoordinates_AndCountsThem()
    {
        var f = new Fixture()
            .WithRoute(Route(7, 3, Place(30, 3), Place(99, 2, coordinates: false), Place(10, 1), Place(20, 4)))
            .ProviderReturnsSnap(4);

        var lookup = await f.Service.GetRouteDirectionsAsync(7, TravelMode.Cycling, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.Found, lookup.Status);
        var directions = lookup.Directions!;
        Assert.Equal(1, directions.SkippedPlaces);
        Assert.Equal(new[] { 10, 30, 20 }, directions.Stops.Select(s => s.PlaceId));
        Assert.Equal(new[] { 1, 2, 3 }, directions.Stops.Select(s => s.Order));
        Assert.Equal(new[] { (10, 30), (30, 20) }, directions.Legs.Select(l => (l.FromPlaceId, l.ToPlaceId)));
        var call = Assert.Single(f.Provider.ReceivedCalls());
        var sent = (IReadOnlyList<RoutingStop>)call.GetArguments()[1]!;
        Assert.Equal(3, sent.Count);
        Assert.Equal(new RoutingStop(54.69, 25.29), sent[0]);
        Assert.Equal(TravelMode.Cycling, call.GetArguments()[0]);
    }

    [Fact]
    public async Task Directions_CacheEntryIsPerModeAndRoute_InTheCityScope_WithTheConfiguredTtl()
    {
        var f = new Fixture().WithRoute(Route(7, 3, Place(1, 1), Place(2, 2))).ProviderReturnsSnap(4);

        foreach (var mode in Enum.GetValues<TravelMode>())
            await f.Service.GetRouteDirectionsAsync(7, mode, CancellationToken.None);

        Assert.Equal(
            new[] { "directions:walking:route:7", "directions:cycling:route:7", "directions:driving:route:7" },
            f.Cache.Calls.Select(c => c.Name));
        Assert.All(f.Cache.Calls, c =>
        {
            Assert.Equal(CacheScopes.City(3), c.Scope);
            Assert.Equal(TimeSpan.FromHours(5), c.Ttl);
        });
        Assert.Equal(3, f.Cache.Calls.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void CacheName_DiffersForModeAndRoute()
    {
        Assert.NotEqual(DirectionsService.CacheName(TravelMode.Walking, 1), DirectionsService.CacheName(TravelMode.Cycling, 1));
        Assert.NotEqual(DirectionsService.CacheName(TravelMode.Walking, 1), DirectionsService.CacheName(TravelMode.Walking, 2));
    }

    [Fact]
    public async Task Directions_Walking_NeverFinishesOnFoot_EvenWithAFarSnap()
    {
        var f = new Fixture().WithRoute(Route(7, 1, Place(1, 1), Place(2, 2))).ProviderReturnsSnap(400);

        var lookup = await f.Service.GetRouteDirectionsAsync(7, TravelMode.Walking, CancellationToken.None);

        Assert.All(lookup.Directions!.Stops, s =>
        {
            Assert.False(s.FinishOnFoot);
            Assert.Equal(400, s.WalkingDistanceMeters);
        });
    }

    [Theory]
    [InlineData(TravelMode.Cycling)]
    [InlineData(TravelMode.Driving)]
    public async Task Directions_CyclingAndDriving_FinishOnFootOnlyAboveTheThreshold(TravelMode mode)
    {
        var far = new Fixture().WithRoute(Route(7, 1, Place(1, 1), Place(2, 2))).ProviderReturnsSnap(120.4);
        var edge = new Fixture().WithRoute(Route(7, 1, Place(1, 1), Place(2, 2))).ProviderReturnsSnap(50);

        var farStops = (await far.Service.GetRouteDirectionsAsync(7, mode, CancellationToken.None)).Directions!.Stops;
        var edgeStops = (await edge.Service.GetRouteDirectionsAsync(7, mode, CancellationToken.None)).Directions!.Stops;

        Assert.All(farStops, s =>
        {
            Assert.True(s.FinishOnFoot);
            Assert.Equal(120, s.WalkingDistanceMeters);
        });
        Assert.All(edgeStops, s => Assert.False(s.FinishOnFoot));
    }

    [Fact]
    public async Task Directions_NoRouteFromTheProvider_ReturnsNoRoute()
    {
        var f = new Fixture().WithRoute(Route(7, 1, Place(1, 1), Place(2, 2)));
        f.Provider.GetRouteAsync(default, default!, default).ThrowsAsyncForAnyArgs(new NoRouteFoundException("none"));

        var lookup = await f.Service.GetRouteDirectionsAsync(7, TravelMode.Driving, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.NoRoute, lookup.Status);
    }

    [Fact]
    public async Task Directions_ProviderUnavailable_Propagates()
    {
        var f = new Fixture().WithRoute(Route(7, 1, Place(1, 1), Place(2, 2)));
        f.Provider.GetRouteAsync(default, default!, default).ThrowsAsyncForAnyArgs(new RoutingUnavailableException("down"));

        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => f.Service.GetRouteDirectionsAsync(7, TravelMode.Walking, CancellationToken.None));
    }

    [Fact]
    public void Map_RoundsFiguresAndFillsProviderInformation()
    {
        var route = OsrmSamples.ProviderRoute(2);

        var dto = DirectionsService.Map(7, TravelMode.Driving, [10, 20], 2, route, 50);

        Assert.Equal(7, dto.RouteId);
        Assert.Equal("driving", dto.Mode);
        Assert.Equal(1234, dto.DistanceMeters);
        Assert.Equal(900, dto.DurationSeconds);
        Assert.Equal(2, dto.SkippedPlaces);
        Assert.False(dto.TrafficAware);
        Assert.Equal(OsrmRoutingClient.ProviderName, dto.Provider);
        Assert.Contains("OpenStreetMap", dto.Attribution);
        var leg = Assert.Single(dto.Legs);
        Assert.Equal(new DirectionsLegDto(10, 20, 600, 451), leg);
        Assert.Equal(new[] { 54.68, 25.28 }, dto.Stops[0].AccessPoint);
    }
}

public class PlaceIdListTests
{
    [Theory]
    [InlineData("12,5,40", new[] { 12, 5, 40 })]
    [InlineData("1,2", new[] { 1, 2 })]
    public void Valid_KeepsTheOrder(string value, int[] expected)
    {
        Assert.True(PlaceIdList.TryParse(value, out var ids, out _));
        Assert.Equal(expected, ids);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("1,2,3,4,5,6,7,8,9,10,11,12,13")]
    [InlineData("1,1")]
    [InlineData("1,0")]
    [InlineData("1,-2")]
    [InlineData("1,a")]
    [InlineData("1,,2")]
    [InlineData("1, 2")]
    [InlineData("1,99999999999")]
    public void Invalid_IsRejectedWithAMessage(string? value)
    {
        Assert.False(PlaceIdList.TryParse(value, out _, out var error));
        Assert.StartsWith("ids ", error);
    }

    [Fact]
    public void TwelvePlaces_AreAllowed() =>
        Assert.True(PlaceIdList.TryParse(string.Join(',', Enumerable.Range(1, 12)), out _, out _));
}

public class PlacesDirectionsTests
{
    private static PlaceLocation Loc(int id, int city = 3, bool coordinates = true) =>
        new(id, city, coordinates ? 54.68m + id / 1000m : null, coordinates ? 25.28m + id / 1000m : null);

    private static (DirectionsService Service, IRoutingProvider Provider, RecordingCache Cache) Create(params PlaceLocation[] places)
    {
        var locations = Substitute.For<IPlaceLocationReader>();
        locations.GetAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>()).Returns(places);
        var provider = Substitute.For<IRoutingProvider>();
        provider.GetRouteAsync(Arg.Any<TravelMode>(), Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>())
            .Returns(call => OsrmSamples.ProviderRoute(((IReadOnlyList<RoutingStop>)call[1]).Count, 4));
        var cache = new RecordingCache();
        var options = new RoutingOptions { WalkingApproachThresholdMeters = 50, CacheTtl = TimeSpan.FromHours(5) };
        var service = new DirectionsService(
            Substitute.For<IRouteService>(), locations, provider, cache,
            Microsoft.Extensions.Options.Options.Create(options), new TestLogger<DirectionsService>());
        return (service, provider, cache);
    }

    [Fact]
    public async Task Found_UsesRequestOrder_MapsWithNullRouteId_AndCachesPerMode()
    {
        var (service, provider, cache) = Create(Loc(5), Loc(12), Loc(40));

        var lookup = await service.GetPlacesDirectionsAsync([12, 5, 40], TravelMode.Cycling, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.Found, lookup.Status);
        var d = lookup.Directions!;
        Assert.Null(d.RouteId);
        Assert.Equal(0, d.SkippedPlaces);
        Assert.False(d.TrafficAware);
        Assert.Equal(new[] { 12, 5, 40 }, d.Stops.Select(s => s.PlaceId));
        Assert.Equal(new[] { (12, 5), (5, 40) }, d.Legs.Select(l => (l.FromPlaceId, l.ToPlaceId)));
        var sent = (IReadOnlyList<RoutingStop>)Assert.Single(provider.ReceivedCalls()).GetArguments()[1]!;
        Assert.Equal(new RoutingStop(54.692, 25.292), sent[0]);
        var call = Assert.Single(cache.Calls);
        Assert.Equal("directions:cycling:places:12-5-40", call.Name);
        Assert.Equal(CacheScopes.City(3), call.Scope);
        Assert.Equal(TimeSpan.FromHours(5), call.Ttl);
    }

    [Fact]
    public async Task UnknownPlace_ReturnsPlaceNotFound_WithoutAskingTheProvider()
    {
        var (service, provider, cache) = Create(Loc(1));

        var lookup = await service.GetPlacesDirectionsAsync([1, 2], TravelMode.Walking, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.PlaceNotFound, lookup.Status);
        Assert.Equal(2, lookup.PlaceId);
        Assert.Empty(cache.Calls);
        await provider.DidNotReceiveWithAnyArgs().GetRouteAsync(default, default!, default);
    }

    [Fact]
    public async Task PlacesOfDifferentCities_ReturnDifferentCities()
    {
        var (service, _, cache) = Create(Loc(1, city: 1), Loc(2, city: 2));

        var lookup = await service.GetPlacesDirectionsAsync([1, 2], TravelMode.Walking, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.DifferentCities, lookup.Status);
        Assert.Empty(cache.Calls);
    }

    [Fact]
    public async Task PlaceWithoutCoordinates_ReturnsMissingCoordinates_WithItsId()
    {
        var (service, _, _) = Create(Loc(1), Loc(2, coordinates: false));

        var lookup = await service.GetPlacesDirectionsAsync([1, 2], TravelMode.Walking, CancellationToken.None);

        Assert.Equal(DirectionsLookupStatus.MissingCoordinates, lookup.Status);
        Assert.Equal(2, lookup.PlaceId);
    }

    [Fact]
    public async Task ProviderNoRoute_ReturnsNoRoute_AndUnavailableIsPropagated()
    {
        var (service, provider, _) = Create(Loc(1), Loc(2));
        provider.GetRouteAsync(Arg.Any<TravelMode>(), Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>()).ThrowsAsync(new NoRouteFoundException("none"));
        Assert.Equal(
            DirectionsLookupStatus.NoRoute,
            (await service.GetPlacesDirectionsAsync([1, 2], TravelMode.Driving, CancellationToken.None)).Status);

        var (down, downProvider, _) = Create(Loc(1), Loc(2));
        downProvider.GetRouteAsync(Arg.Any<TravelMode>(), Arg.Any<IReadOnlyList<RoutingStop>>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RoutingUnavailableException("down"));
        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => down.GetPlacesDirectionsAsync([1, 2], TravelMode.Driving, CancellationToken.None));
    }

    [Fact]
    public void PlacesCacheName_DiffersForModeAndOrder()
    {
        Assert.NotEqual(
            DirectionsService.PlacesCacheName(TravelMode.Walking, [1, 2]), DirectionsService.PlacesCacheName(TravelMode.Cycling, [1, 2]));
        Assert.NotEqual(
            DirectionsService.PlacesCacheName(TravelMode.Walking, [1, 2]), DirectionsService.PlacesCacheName(TravelMode.Walking, [2, 1]));
    }
}

public class RoutingOptionsValidationTests
{
    private static RoutingOptions Resolve(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTravelRouting(configuration);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<RoutingOptions>>().Value;
    }

    [Fact]
    public void Defaults_AreValid_AndPointAtTheFossgisServers()
    {
        var options = Resolve([]);

        Assert.Equal("https://routing.openstreetmap.de/", options.BaseUrl);
        Assert.Equal(TimeSpan.FromSeconds(1), options.MinRequestInterval);
    }

    [Fact]
    public void ZeroInterval_IsAllowed() =>
        Assert.Equal(TimeSpan.Zero, Resolve(new() { ["Routing:MinRequestInterval"] = "00:00:00" }).MinRequestInterval);

    [Theory]
    [InlineData("Routing:BaseUrl", "http://routing.example.org/")]
    [InlineData("Routing:BaseUrl", "not a url")]
    [InlineData("Routing:TimeoutSeconds", "0")]
    [InlineData("Routing:TimeoutSeconds", "31")]
    [InlineData("Routing:MinRequestInterval", "-00:00:01")]
    [InlineData("Routing:MinRequestInterval", "00:00:11")]
    [InlineData("Routing:CacheTtl", "00:00:00")]
    [InlineData("Routing:CacheTtl", "8.00:00:00")]
    [InlineData("Routing:WalkingApproachThresholdMeters", "-1")]
    [InlineData("Routing:WalkingApproachThresholdMeters", "1001")]
    public void OutOfRangeSettings_AreRejected(string key, string value) =>
        Assert.Throws<OptionsValidationException>(() => Resolve(new() { [key] = value }));
}
