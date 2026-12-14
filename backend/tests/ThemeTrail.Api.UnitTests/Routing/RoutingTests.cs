using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.UnitTests.Support;
using ThemeTrail.Api.UnitTests.Weather;

namespace ThemeTrail.Api.UnitTests.Routing;

/// <summary>Payloads shaped like real OSRM route answers (https://project-osrm.org/docs/v5.24.0/api/#route-service).</summary>
internal static class OsrmSamples
{
    public static string Route(
        int stops, double snapDistance = 4.2, string code = "Ok", bool geometry = true, int? legs = null,
        int? waypoints = null, double[]? badPoint = null)
    {
        var points = new List<double[]> { new[] { 25.2797, 54.6872 }, new[] { 25.2801, 54.6879 }, new[] { 25.2815, 54.6883 } };
        if (badPoint is not null) points.Add(badPoint);

        var route = new Dictionary<string, object?>
        {
            ["distance"] = 1234.5,
            ["duration"] = 900.4,
            ["legs"] = Enumerable.Range(0, legs ?? stops - 1)
                .Select(_ => new { distance = 600.2, duration = 450.7 }).ToArray(),
        };
        if (geometry) route["geometry"] = new { type = "LineString", coordinates = points };

        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["code"] = code,
            ["routes"] = new[] { route },
            ["waypoints"] = Enumerable.Range(0, waypoints ?? stops)
                .Select(i => new { location = new[] { 25.28 + i * 0.001, 54.68 + i * 0.001 }, distance = snapDistance }).ToArray(),
        });
    }

    public static ProviderRoute ProviderRoute(int stops, double snapDistance = 4.2) =>
        OsrmRoutingClient.Parse(JsonDocument.Parse(Route(stops, snapDistance)).RootElement, stops);
}

public class TravelModeTests
{
    [Theory]
    [InlineData(null, TravelMode.Walking)]
    [InlineData("", TravelMode.Walking)]
    [InlineData("  ", TravelMode.Walking)]
    [InlineData("walking", TravelMode.Walking)]
    [InlineData("Cycling", TravelMode.Cycling)]
    [InlineData("DRIVING", TravelMode.Driving)]
    [InlineData(" driving ", TravelMode.Driving)]
    public void TryParse_AcceptsKnownModesCaseInsensitively_AndDefaultsToWalking(string? value, TravelMode expected)
    {
        Assert.True(TravelModes.TryParse(value, out var mode));
        Assert.Equal(expected, mode);
    }

    [Theory]
    [InlineData("bike")]
    [InlineData("car")]
    [InlineData("walk")]
    [InlineData("0")]
    [InlineData("walking;driving")]
    public void TryParse_RejectsUnknownModes(string value) =>
        Assert.False(TravelModes.TryParse(value, out _));

    [Fact]
    public void Names_RoundTripThroughTryParseAndToName()
    {
        Assert.Equal(new[] { "walking", "cycling", "driving" }, TravelModes.Names);
        foreach (var name in TravelModes.Names)
        {
            Assert.True(TravelModes.TryParse(name, out var mode));
            Assert.Equal(name, mode.ToName());
        }
    }

    [Fact]
    public void ToName_UndefinedMode_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ((TravelMode)42).ToName());
}

public class OsrmRoutingClientTests
{
    private static readonly RoutingStop[] TwoStops = [new(54.687157, 25.279652), new(54.6869, 25.2905)];

    private static (OsrmRoutingClient Client, StubHandler Handler, TestLogger<OsrmRoutingClient> Log) Create(
        StubHandler handler, TimeSpan? timeout = null, TimeSpan? interval = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://routing.openstreetmap.de/") };
        if (timeout is { } t) http.Timeout = t;
        var gate = new RoutingRequestGate(
            Options.Create(new RoutingOptions { MinRequestInterval = interval ?? TimeSpan.Zero }), TimeProvider.System);
        var log = new TestLogger<OsrmRoutingClient>();
        return (new OsrmRoutingClient(http, gate, log), handler, log);
    }

    [Theory]
    [InlineData(TravelMode.Walking, "routed-foot/route/v1/foot/")]
    [InlineData(TravelMode.Cycling, "routed-bike/route/v1/bike/")]
    [InlineData(TravelMode.Driving, "routed-car/route/v1/driving/")]
    public void ProfilePath_SelectsTheServerOfTheMode(TravelMode mode, string expected) =>
        Assert.Equal(expected, OsrmRoutingClient.ProfilePath(mode));

    [Fact]
    public void ProfilePath_UndefinedMode_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => OsrmRoutingClient.ProfilePath((TravelMode)42));

    [Fact]
    public void BuildRequestUri_PutsLongitudeFirst_WithInvariantCultureAndNoTrailingZeros()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
        try
        {
            var uri = OsrmRoutingClient.BuildRequestUri(TravelMode.Cycling, [new(54.687157, 25.279652), new(54.5, 25.25)]);

            Assert.Equal(
                "routed-bike/route/v1/bike/25.279652,54.687157;25.25,54.5?overview=full&geometries=geojson&steps=false", uri);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task GetRoute_ParsesGeometryLegsAndWaypoints_AndSendsTheModeProfile()
    {
        var (client, handler, _) = Create(StubHandler.Json(OsrmSamples.Route(2)));

        var route = await client.GetRouteAsync(TravelMode.Driving, TwoStops, CancellationToken.None);

        Assert.Equal(1234.5, route.DistanceMeters);
        Assert.Equal(900.4, route.DurationSeconds);
        Assert.Equal(3, route.Coordinates.Count);
        // GeoJSON is [lon, lat]; the API exposes [lat, lon].
        Assert.Equal(new[] { 54.6872, 25.2797 }, route.Coordinates[0]);
        var leg = Assert.Single(route.Legs);
        Assert.Equal(new ProviderLeg(600.2, 450.7), leg);
        Assert.Equal(2, route.Waypoints.Count);
        Assert.Equal(new ProviderWaypoint(54.68, 25.28, 4.2), route.Waypoints[0]);
        var uri = Assert.Single(handler.Requests);
        Assert.Equal("/routed-car/route/v1/driving/25.279652,54.687157;25.2905,54.6869", uri.AbsolutePath);
        Assert.Equal("?overview=full&geometries=geojson&steps=false", uri.Query);
    }

    [Fact]
    public async Task GetRoute_NoRoute_ThrowsNoRouteFound_EvenWithHttp400()
    {
        var (client, _, _) = Create(StubHandler.Json("""{"code":"NoRoute","message":"Impossible route between points"}""", HttpStatusCode.BadRequest));

        await Assert.ThrowsAsync<NoRouteFoundException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
    }

    [Fact]
    public async Task GetRoute_NoSegment_ThrowsNoRouteFound()
    {
        var (client, _, _) = Create(StubHandler.Json("""{"code":"NoSegment","message":"Could not find a matching segment"}""", HttpStatusCode.BadRequest));

        await Assert.ThrowsAsync<NoRouteFoundException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate limit")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    [InlineData(HttpStatusCode.BadGateway, "502")]
    public async Task GetRoute_HttpError_ThrowsRoutingUnavailable(HttpStatusCode status, string messagePart)
    {
        var (client, _, log) = Create(StubHandler.Json("""{"message":"fail"}""", status));

        var ex = await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));

        Assert.Contains(messagePart, ex.Message);
        Assert.Contains(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task GetRoute_NonJsonErrorPage_ThrowsRoutingUnavailable()
    {
        var (client, _, _) = Create(StubHandler.Json("<html>Bad gateway</html>", HttpStatusCode.BadGateway));

        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
    }

    [Fact]
    public async Task GetRoute_SuccessStatusWithNonJsonBody_ThrowsRoutingUnavailable()
    {
        // Regression: a 200 proxy page used to escape as JsonException (HTTP 500 instead of 503).
        var (client, _, log) = Create(StubHandler.Json("<html>Maintenance</html>", HttpStatusCode.OK));

        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Driving, TwoStops, CancellationToken.None));
        Assert.Contains(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task GetRoute_NetworkFailure_ThrowsRoutingUnavailable()
    {
        var (client, _, _) = Create(new StubHandler((_, _) => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
    }

    [Fact]
    public async Task GetRoute_Timeout_ThrowsRoutingUnavailable_WithinTheBudget()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var (client, _, _) = Create(handler, timeout: TimeSpan.FromMilliseconds(200));

        var watch = Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
        watch.Stop();

        Assert.Contains("in time", ex.Message);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task GetRoute_CallerCancellation_IsNotReportedAsProviderFailure()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var (client, _, _) = Create(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, cts.Token));
    }

    [Fact]
    public async Task GetRoute_FewerThanTwoStops_Throws()
    {
        var (client, handler, _) = Create(StubHandler.Json(OsrmSamples.Route(2)));

        await Assert.ThrowsAsync<ArgumentException>(
            () => client.GetRouteAsync(TravelMode.Walking, [new(1, 1)], CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Parse_WithoutSnapDistance_UsesZero()
    {
        var json = OsrmSamples.Route(2).Replace(",\"distance\":4.2", "");
        Assert.DoesNotContain("4.2}", json);

        var route = OsrmRoutingClient.Parse(JsonDocument.Parse(json).RootElement, 2);

        Assert.All(route.Waypoints, w => Assert.Equal(0, w.SnapDistanceMeters));
    }

    [Fact]
    public void Parse_ThreeStops_ReturnsTwoLegsAndThreeWaypoints()
    {
        var route = OsrmRoutingClient.Parse(JsonDocument.Parse(OsrmSamples.Route(3)).RootElement, 3);

        Assert.Equal(2, route.Legs.Count);
        Assert.Equal(3, route.Waypoints.Count);
    }

    public static TheoryData<string, int> MalformedPayloads => new()
    {
        { OsrmSamples.Route(2, code: "InvalidQuery"), 2 },
        { OsrmSamples.Route(2, geometry: false), 2 },
        { OsrmSamples.Route(3, legs: 1), 3 },
        { OsrmSamples.Route(2, legs: 2), 2 },
        { OsrmSamples.Route(2, waypoints: 1), 2 },
        { OsrmSamples.Route(2, badPoint: [25.28, 91.0]), 2 },
        { OsrmSamples.Route(2, badPoint: [181.0, 54.0]), 2 },
        { """{"code":"Ok","routes":[],"waypoints":[]}""", 2 },
        { """{"code":"Ok"}""", 2 },
        { """{"routes":[]}""", 2 },
        { """{"code":"Ok","routes":[{"distance":1,"duration":1,"geometry":{"type":"LineString","coordinates":[[25.2,54.6]]},"legs":[{"distance":1,"duration":1}]}],"waypoints":[{"location":[25.2,54.6]},{"location":[25.3,54.7]}]}""", 2 },
        { """{"code":"Ok","routes":[{"distance":1,"duration":1,"geometry":{"type":"LineString","coordinates":[[25.2]]},"legs":[]}],"waypoints":[]}""", 2 },
    };

    [Theory]
    [MemberData(nameof(MalformedPayloads))]
    public void Parse_MalformedPayload_ThrowsRoutingUnavailable(string json, int stops) =>
        Assert.Throws<RoutingUnavailableException>(() => OsrmRoutingClient.Parse(JsonDocument.Parse(json).RootElement, stops));

    [Fact]
    public async Task GetRoute_MalformedPayload_ThrowsRoutingUnavailable()
    {
        var (client, _, _) = Create(StubHandler.Json(OsrmSamples.Route(2, geometry: false)));

        await Assert.ThrowsAsync<RoutingUnavailableException>(
            () => client.GetRouteAsync(TravelMode.Walking, TwoStops, CancellationToken.None));
    }
}

public class RoutingRequestGateTests
{
    private static RoutingRequestGate Gate(TimeSpan interval) =>
        new(Options.Create(new RoutingOptions { MinRequestInterval = interval }), TimeProvider.System);

    /// <summary>A clock the test moves by hand; timers still run on real time.</summary>
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task Enter_SpacesRequestsByTheConfiguredInterval()
    {
        var gate = Gate(TimeSpan.FromMilliseconds(300));
        var watch = Stopwatch.StartNew();

        using (await gate.EnterAsync(CancellationToken.None)) { }
        var afterFirst = watch.Elapsed;
        using (await gate.EnterAsync(CancellationToken.None)) { }
        using (await gate.EnterAsync(CancellationToken.None)) { }
        watch.Stop();

        Assert.True(afterFirst < TimeSpan.FromMilliseconds(250), $"first took {afterFirst}");
        // Two more entries need two intervals; allow timer jitter below the nominal value.
        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(550), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task Enter_ConcurrentCallers_AreSerialised()
    {
        var gate = Gate(TimeSpan.FromMilliseconds(100));
        var inside = 0;
        var maxInside = 0;

        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            using (await gate.EnterAsync(CancellationToken.None))
            {
                var now = Interlocked.Increment(ref inside);
                int seen;
                while ((seen = Volatile.Read(ref maxInside)) < now && Interlocked.CompareExchange(ref maxInside, now, seen) != seen) { }
                await Task.Delay(20);
                Interlocked.Decrement(ref inside);
            }
        }));

        Assert.Equal(1, maxInside);
    }

    [Fact]
    public async Task Enter_ZeroInterval_DoesNotWait()
    {
        var gate = Gate(TimeSpan.Zero);
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 5; i++)
        {
            using (await gate.EnterAsync(CancellationToken.None)) { }
        }

        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(500), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task Enter_CancelledWhileWaiting_ReleasesTheGate()
    {
        // A long interval on a controlled clock: the second caller is always still waiting when it is
        // cancelled, however slow the machine is.
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        var gate = new RoutingRequestGate(
            Options.Create(new RoutingOptions { MinRequestInterval = TimeSpan.FromHours(1) }), clock);
        using (await gate.EnterAsync(CancellationToken.None)) { }
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.EnterAsync(cts.Token));

        // The semaphore was released: once the interval has passed the next caller gets in at once
        // instead of hanging.
        clock.Now += TimeSpan.FromHours(2);
        var next = gate.EnterAsync(CancellationToken.None);
        var finished = await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(next, finished);
        (await next).Dispose();
    }

    [Fact]
    public async Task Enter_DisposingTheSlotTwice_ReleasesOnlyOnce()
    {
        var gate = Gate(TimeSpan.Zero);
        var slot = await gate.EnterAsync(CancellationToken.None);
        slot.Dispose();
        slot.Dispose();

        using var first = await gate.EnterAsync(CancellationToken.None);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.EnterAsync(cts.Token));
    }
}
