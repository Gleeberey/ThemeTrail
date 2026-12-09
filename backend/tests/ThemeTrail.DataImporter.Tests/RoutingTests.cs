using System.Net;
using System.Text.Json;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Routing;
using ThemeTrail.DataImporter.Validation;

namespace ThemeTrail.DataImporter.Tests;

public class OsrmClientTests
{
    private const string Ok = """
        {"code":"Ok","routes":[{"distance":1234.4,"duration":901.2,
         "geometry":{"type":"LineString","coordinates":[[25.28,54.68],[25.281,54.681],[25.282,54.682]]}}],"waypoints":[]}
        """;

    private static IReadOnlyList<(decimal, decimal)> Stops => [(54.68m, 25.28m), (54.682m, 25.282m)];

    [Fact]
    public void Parse_ConvertsLonLatToLatLon_AndReadsDistanceAndDuration()
    {
        var route = OsrmClient.Parse(Ok);

        Assert.Equal(1234.4, route.DistanceMeters);
        Assert.Equal(901.2, route.DurationSeconds);
        Assert.Equal(3, route.Points.Count);
        Assert.Equal((54.68, 25.28), route.Points[0]);
        Assert.Equal((54.682, 25.282), route.Points[2]);
    }

    [Theory]
    [InlineData("""{"code":"NoRoute","routes":[]}""")]
    [InlineData("""{"routes":[]}""")]
    [InlineData("""{"code":"Ok"}""")]
    [InlineData("""{"code":"Ok","routes":[]}""")]
    [InlineData("""{"code":"Ok","routes":[{"distance":1,"duration":1}]}""")]
    [InlineData("""{"code":"Ok","routes":[{"distance":1,"duration":1,"geometry":{"coordinates":[[1]]}}]}""")]
    [InlineData("""{"code":"Ok","routes":[{"distance":1,"duration":1,"geometry":{"coordinates":[[1,2]]}}]}""")]
    public void Parse_RejectsUnusableResponses(string json) =>
        Assert.Throws<InvalidDataException>(() => OsrmClient.Parse(json));

    [Fact]
    public void BuildUrl_UsesLonLatOrder_InvariantCulture_AndRequestedOptions()
    {
        var url = OsrmClient.BuildUrl(OsrmClient.DefaultBaseUrl, Stops);

        Assert.Equal(
            "https://routing.openstreetmap.de/routed-foot/route/v1/foot/25.28,54.68;25.282,54.682?overview=full&geometries=geojson&steps=false",
            url);
    }

    [Fact]
    public async Task GetRoute_SendsOneRequest_AndParsesTheResponse()
    {
        var handler = new FakeHandler(FakeHandler.Json(Ok));
        var client = new OsrmClient(new HttpClient(handler), "https://osrm.test/foot/");

        var route = await client.GetRouteAsync(Stops, CancellationToken.None);

        Assert.Equal(3, route.Points.Count);
        Assert.StartsWith("https://osrm.test/foot/25.28,54.68;25.282,54.682?", Assert.Single(handler.Requests).ToString());
    }

    [Fact]
    public async Task GetRoute_Throws_OnHttpErrorAndOnTooFewStops()
    {
        var client = new OsrmClient(new HttpClient(new FakeHandler(FakeHandler.Json("{}", HttpStatusCode.BadRequest))));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRouteAsync(Stops, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetRouteAsync([(54.68m, 25.28m)], CancellationToken.None));
    }
}

public class PathSimplifierTests
{
    [Fact]
    public void Simplify_DropsCollinearPoints_AndKeepsEndpointsAndCorners()
    {
        (double, double)[] points = [(54.0, 25.0), (54.001, 25.0), (54.002, 25.0), (54.002, 25.002), (54.002, 25.004)];

        var result = PathSimplifier.Simplify(points.Select(p => (p.Item1, p.Item2)).ToList(), 3);

        Assert.Equal([(54.0, 25.0), (54.002, 25.0), (54.002, 25.004)], result);
    }

    [Fact]
    public void Simplify_KeepsPointsThatDeviateMoreThanTheTolerance()
    {
        var points = new List<(double, double)> { (54.0, 25.0), (54.0005, 25.001), (54.0, 25.002) };

        Assert.Equal(3, PathSimplifier.Simplify(points, 3).Count);
        Assert.Equal(2, PathSimplifier.Simplify(points, 500).Count);
    }

    [Fact]
    public void Simplify_HandlesDegenerateInput()
    {
        Assert.Single(PathSimplifier.Simplify([(54.0, 25.0)], 3));
        var closedLoop = new List<(double, double)> { (54.0, 25.0), (54.001, 25.001), (54.0, 25.0) };
        Assert.Equal(3, PathSimplifier.Simplify(closedLoop, 3).Count);
    }

    [Fact]
    public void SimplifyToBudget_WidensTheToleranceUntilThePointBudgetIsMet()
    {
        var wave = Enumerable.Range(0, 2000)
            .Select(i => (54.0 + i * 0.00001, 25.0 + Math.Sin(i / 20.0) * 0.0003))
            .ToList();

        var result = PathSimplifier.SimplifyToBudget(wave, 800, 3);

        Assert.True(result.Count <= 800);
        Assert.True(result.Count > 2);
        Assert.Equal(wave[0], result[0]);
        Assert.Equal(wave[^1], result[^1]);
        Assert.Same(wave, PathSimplifier.SimplifyToBudget(wave, 5000, 3));
    }
}

public class PathBuilderTests
{
    private static string Response(double distance, double duration, string coordinates) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $$$"""{"code":"Ok","routes":[{"distance":{{{distance}}},"duration":{{{duration}}},"geometry":{"coordinates":{{{coordinates}}}}}]}""");

    [Fact]
    public async Task Apply_AddsPathsAndReplacesEstimates_WithPausesBetweenRequests()
    {
        var catalog = Samples.Catalog(
            Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2", 54.685m, 25.285m), Samples.Place("Q3", 54.69m, 25.29m)),
            Samples.Route("heritage", Samples.Place("Q4"), Samples.Place("Q5", 54.685m, 25.285m)),
            Samples.Route("architecture", Samples.Place("Q6", null, null), Samples.Place("Q7")));
        var handler = new FakeHandler(FakeHandler.Json(Response(1801.6, 1201, "[[25.28,54.68],[25.29,54.69]]")));
        var pauses = new List<TimeSpan>();
        var builder = new PathBuilder(new OsrmClient(new HttpClient(handler)), TimeSpan.FromSeconds(1),
            (span, _) => { pauses.Add(span); return Task.CompletedTask; });

        var result = await builder.ApplyAsync(catalog, TextWriter.Null, CancellationToken.None);

        var routes = result.Cities[0].Routes;
        Assert.Equal(2, handler.Requests.Count);           // the route with a single located stop is skipped
        Assert.Equal([TimeSpan.FromSeconds(1)], pauses);   // no pause before the first request
        Assert.Equal(1802, routes[0].DistanceMeters);
        Assert.Equal(21, routes[0].DurationMinutes);       // 1201 s rounded up
        Assert.Equal(1802, routes[0].Path!.DistanceMeters);
        Assert.Equal("osrm-foot", routes[0].Path!.Source);
        Assert.Contains("FOSSGIS", routes[0].Path!.Attribution);
        Assert.Equal([54.68, 25.28], routes[0].Path!.Coordinates[0]);
        Assert.Null(routes[2].Path);
        Assert.Equal(catalog.Cities[0].Routes[2], routes[2]);
    }

    [Fact]
    public void ToPath_RoundsCoordinates_AndSimplifiesLongPaths()
    {
        var points = Enumerable.Range(0, 3000)
            .Select(i => (54.0 + i * 0.0000012345678, 25.0 + Math.Sin(i / 15.0) * 0.0004))
            .ToList();

        var path = PathBuilder.ToPath(new OsrmRoute(points, 3000.4, 59.0));

        Assert.True(path.Coordinates.Count <= PathBuilder.MaxPoints);
        Assert.All(path.Coordinates, c => Assert.Equal(Math.Round(c[0], 6), c[0]));
        Assert.Equal(3000, path.DistanceMeters);
        Assert.Equal(1, path.DurationMinutes);
    }
}

public class WalkingPathValidationTests
{
    private static Catalog Valid() => Samples.ValidCatalog();

    private static IReadOnlyList<string> Errors(Func<CatalogRoute, CatalogRoute> change)
    {
        var catalog = Valid();
        var city = catalog.Cities[0];
        var changed = catalog with { Cities = [city with { Routes = [change(city.Routes[0])] }] };
        return CatalogValidator.Validate(changed).Errors;
    }

    private static CatalogRoute WithPath(CatalogRoute r, Func<CatalogPath, CatalogPath> change)
    {
        var path = change(r.Path!);
        return r with { Path = path, DistanceMeters = path.DistanceMeters, DurationMinutes = path.DurationMinutes };
    }

    [Fact]
    public void ValidPath_HasNoErrors() => Assert.Empty(Errors(r => r));

    [Fact]
    public void MissingPath_IsRejected() =>
        Assert.Contains(Errors(r => r with { Path = null }), e => e.Contains("walking path is missing"));

    [Fact]
    public void RouteWithoutTwoLocatedStops_NeedsNoPath()
    {
        var route = Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2", null, null), Samples.Place("Q3", null, null));
        Assert.Null(route.Path);
        Assert.DoesNotContain(CatalogValidator.Validate(Samples.Catalog(route)).Errors, e => e.Contains("walking path"));
    }

    [Fact]
    public void TooShortAndMalformedPaths_AreRejected()
    {
        Assert.Contains(Errors(r => WithPath(r, p => p with { Coordinates = [[54.68, 25.28]] })), e => e.Contains("fewer than two"));
        Assert.Contains(Errors(r => WithPath(r, p => p with { Coordinates = [[54.68, 25.28], [95, 25.3]] })), e => e.Contains("out-of-range"));
        Assert.Contains(Errors(r => WithPath(r, p => p with { Coordinates = [[54.68, 25.28], [54.69]] })), e => e.Contains("malformed"));
        Assert.Contains(Errors(r => WithPath(r, p => p with { Coordinates = [[54.68, 25.28], [0, 0]] })), e => e.Contains("out-of-range"));
    }

    [Fact]
    public void PathMustStartAndEndNearTheStops()
    {
        var far = Errors(r => WithPath(r, p => p with { Coordinates = [[54.70, 25.30], [54.71, 25.31]] }));
        Assert.Contains(far, e => e.Contains("starts more than"));
        Assert.Contains(far, e => e.Contains("ends more than"));
    }

    [Fact]
    public void PathShorterThanTheStraightLine_IsRejected()
    {
        var errors = Errors(r => WithPath(r, p => p with { DistanceMeters = 300, DurationMinutes = 4 }));
        Assert.Contains(errors, e => e.Contains("shorter than the straight line"));
    }

    [Theory]
    [InlineData(1500, 60)]
    [InlineData(1500, 5)]
    public void ImplausibleWalkingSpeed_IsRejected(int meters, int minutes)
    {
        var errors = Errors(r => WithPath(r, p => p with { DistanceMeters = meters, DurationMinutes = minutes }));
        Assert.Contains(errors, e => e.Contains("implausible"));
    }

    [Fact]
    public void MissingAttribution_NonPositiveValues_AndMismatchWithRoute_AreRejected()
    {
        Assert.Contains(Errors(r => WithPath(r, p => p with { Attribution = " " })), e => e.Contains("no source or attribution"));
        Assert.Contains(Errors(r => WithPath(r, p => p with { DistanceMeters = 0 })), e => e.Contains("not positive"));
        Assert.Contains(Errors(r => r with { DistanceMeters = r.DistanceMeters + 10 }), e => e.Contains("differ from the walking path"));
    }
}

public class CatalogPathJsonTests
{
    [Fact]
    public void Path_RoundTripsWithOneCompactPairPerElement()
    {
        var route = Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2", 54.685m, 25.285m), Samples.Place("Q3", 54.69m, 25.29m));
        var catalog = Samples.Catalog(route);

        var json = Json.Write(catalog);
        var back = Json.Read<Catalog>(json);

        Assert.Contains("[54.68,25.28]", json);
        Assert.Equal(route.Path!.Coordinates.Select(c => c.ToArray()), back.Cities[0].Routes[0].Path!.Coordinates);
        Assert.Equal(route.Path.DistanceMeters, back.Cities[0].Routes[0].Path!.DistanceMeters);
        using var document = JsonDocument.Parse(json);
        Assert.Equal("osrm-foot", document.RootElement.GetProperty("cities")[0].GetProperty("routes")[0]
            .GetProperty("path").GetProperty("source").GetString());
    }

    [Fact]
    public void CommittedCatalog_HasAPathForEveryRoute()
    {
        var catalog = Json.Read<Catalog>(File.ReadAllText(Samples.RepoFile(RepoPaths.CatalogRelative)));
        var routes = catalog.Cities.SelectMany(c => c.Routes).ToList();

        Assert.Equal(85, routes.Count);
        Assert.All(routes, r =>
        {
            Assert.NotNull(r.Path);
            Assert.Equal(r.DistanceMeters, r.Path!.DistanceMeters);
            Assert.InRange(r.Path.Coordinates.Count, 2, PathBuilder.MaxPoints);
            Assert.Contains("OpenStreetMap", r.Path.Attribution);
        });
    }
}
