using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ThemeTrail.Api.Routing;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>
/// Stands in for the FOSSGIS OSRM foot table and route services: times proportional to the straight line
/// (80 m per minute), and a route straight through the requested points.
/// </summary>
public sealed class FakeOsrmPlanning : HttpMessageHandler
{
    public List<string> Paths { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (Paths) Paths.Add(uri.AbsolutePath + uri.Query);
        if (Status != HttpStatusCode.OK)
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("{\"message\":\"down\"}") });

        var points = uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..]
            .Split(';')
            .Select(pair => pair.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())
            .ToList();
        var json = uri.AbsolutePath.Contains("/table/") ? Table(points, uri.Query.Contains("sources=0")) : Route(points);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }

    private static double Meters(double[] a, double[] b) => RoutePlanner.HaversineMeters(a[1], a[0], b[1], b[0]) * 1.3;

    private static string Table(List<double[]> points, bool firstRowOnly)
    {
        var rows = firstRowOnly ? points.Take(1) : points;
        return JsonSerializer.Serialize(new
        {
            code = "Ok",
            durations = rows.Select(a => points.Select(b => Meters(a, b) / 80 * 60).ToArray()).ToArray(),
            distances = rows.Select(a => points.Select(b => Meters(a, b)).ToArray()).ToArray(),
        });
    }

    private static string Route(List<double[]> points)
    {
        var legs = points.Zip(points.Skip(1), (a, b) => new { distance = Meters(a, b), duration = Meters(a, b) / 80 * 60 }).ToArray();
        return JsonSerializer.Serialize(new
        {
            code = "Ok",
            routes = new[]
            {
                new
                {
                    distance = legs.Sum(l => l.distance),
                    duration = legs.Sum(l => l.duration),
                    geometry = new { type = "LineString", coordinates = points },
                    legs,
                },
            },
            waypoints = points.Select(p => new { location = p, distance = 3.0 }).ToArray(),
        });
    }
}

public sealed class PlanApiFactory(string connectionString, Dictionary<string, string?> settings, FakeOsrmPlanning provider)
    : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ThemeTrailDatabase", connectionString);
        builder.UseSetting("Cors:AllowedOrigins:0", TestEnvironment.AllowedOrigin);
        foreach (var (key, value) in settings)
        {
            if (value is not null) builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
            services.AddHttpClient<ITravelPlanningProvider, OsrmPlanningClient>().ConfigurePrimaryHttpMessageHandler(() => provider));
    }
}

[Collection(DatabaseCollection.Name)]
public class RoutePlanIntegrationTests(TestEnvironment env, InfraFixture infra) : IClassFixture<InfraFixture>
{
    private PlanApiFactory Factory(FakeOsrmPlanning provider) => new(env.AppConnectionString, new Dictionary<string, string?>
    {
        ["Cache:ConnectTimeoutMs"] = "300",
        ["Routing:MinRequestInterval"] = "00:00:00",
        ["Redis:ConnectionString"] = infra.RedisConnectionString,
    }, provider);

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    /// <summary>City, theme and a start next to the first place of catalog route 1 (Vilnius, history).</summary>
    private static async Task<(int CityId, int ThemeId, double Lat, double Lon, int Places)> FirstRoute(HttpClient client)
    {
        var route = await Json(await client.GetAsync("/api/routes/1"));
        var place = route.GetProperty("places")[0];
        return (route.GetProperty("cityId").GetInt32(), route.GetProperty("themeId").GetInt32(),
            place.GetProperty("latitude").GetDouble() + 0.0005, place.GetProperty("longitude").GetDouble(),
            route.GetProperty("places").GetArrayLength());
    }

    private static object Body(int cityId, int themeId, double lat, double lon, int minutes) =>
        new { cityId, themeId, durationMinutes = minutes, start = new { latitude = lat, longitude = lon } };

    [Fact]
    public async Task Plan_ReturnsPlacesOfTheTheme_WithinTheBudget_AndNothingWithTheStartIsCached()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrmPlanning();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (cityId, themeId, lat, lon, places) = await FirstRoute(client);

        var response = await client.PostAsJsonAsync("/api/routes/plan", Body(cityId, themeId, lat, lon, 180));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var plan = await Json(response);
        var stops = plan.GetProperty("stops");
        Assert.InRange(stops.GetArrayLength(), 1, 6);
        Assert.True(plan.GetProperty("totalMinutes").GetInt32() <= 180 + 10);
        Assert.Equal(plan.GetProperty("walkingMinutes").GetInt32() + plan.GetProperty("stopMinutes").GetInt32(),
            plan.GetProperty("totalMinutes").GetInt32());
        Assert.Equal(10, plan.GetProperty("minutesPerStop").GetInt32());
        Assert.False(plan.GetProperty("approximate").GetBoolean());
        Assert.Equal(stops.GetArrayLength() + 1, plan.GetProperty("coordinates").GetArrayLength());
        Assert.True(plan.GetProperty("candidateCount").GetInt32() >= places);
        Assert.False(string.IsNullOrEmpty(stops[0].GetProperty("place").GetProperty("name").GetString()));

        // One walking route request from the start, through the planned stops.
        var path = Assert.Single(provider.Paths);
        Assert.StartsWith("/routed-foot/route/v1/foot/", path);
        Assert.Contains(lon.ToString("0.######", CultureInfo.InvariantCulture), path);

        var keys = await infra.RedisKeysAsync();
        Assert.DoesNotContain(keys, k => k.Contains("plan"));
        Assert.DoesNotContain(keys, k => k.Contains(lat.ToString("0.000", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Plan_SameRequestTwice_GivesTheSameWalk()
    {
        await using var factory = Factory(new FakeOsrmPlanning());
        using var client = factory.CreateClient();
        var (cityId, themeId, lat, lon, _) = await FirstRoute(client);

        var first = await Json(await client.PostAsJsonAsync("/api/routes/plan", Body(cityId, themeId, lat, lon, 90)));
        var second = await Json(await client.PostAsJsonAsync("/api/routes/plan", Body(cityId, themeId, lat, lon, 90)));

        Assert.Equal(first.GetProperty("stops").GetRawText(), second.GetProperty("stops").GetRawText());
        Assert.Equal(first.GetProperty("totalMinutes").GetInt32(), second.GetProperty("totalMinutes").GetInt32());
    }

    [Fact]
    public async Task Plan_ProviderDown_ReturnsAnApproximatePlan()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrmPlanning { Status = HttpStatusCode.ServiceUnavailable };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (cityId, themeId, lat, lon, _) = await FirstRoute(client);

        var response = await client.PostAsJsonAsync("/api/routes/plan", Body(cityId, themeId, lat, lon, 120));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var plan = await Json(response);
        Assert.True(plan.GetProperty("approximate").GetBoolean());
        Assert.Equal(0, plan.GetProperty("coordinates").GetArrayLength());
    }

    [Fact]
    public async Task Plan_StartFarAway_IsAProblemWithReason()
    {
        await using var factory = Factory(new FakeOsrmPlanning());
        using var client = factory.CreateClient();
        var (cityId, themeId, _, _, _) = await FirstRoute(client);

        var response = await client.PostAsJsonAsync("/api/routes/plan", Body(cityId, themeId, 52.52, 13.405, 120));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await Json(response);
        Assert.Equal("start-too-far", problem.GetProperty("reason").GetString());
        Assert.True(problem.GetProperty("distanceMeters").GetInt32() > 10_000);
    }

    [Fact]
    public async Task Plan_UnknownTheme_IsNotFoundWithReason()
    {
        await using var factory = Factory(new FakeOsrmPlanning());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/routes/plan", Body(1, 9999, 54.68, 25.28, 120));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("no-places", (await Json(response)).GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData(59, 54.68, 25.28)]
    [InlineData(181, 54.68, 25.28)]
    [InlineData(120, 91, 25.28)]
    [InlineData(120, 54.68, -181)]
    public async Task Plan_InvalidInput_IsAValidationProblem(int minutes, double lat, double lon)
    {
        await using var factory = Factory(new FakeOsrmPlanning());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/routes/plan", Body(1, 1, lat, lon, minutes));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Plan_MissingStart_IsAValidationProblem()
    {
        await using var factory = Factory(new FakeOsrmPlanning());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/routes/plan", new { cityId = 1, themeId = 1, durationMinutes = 120 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
