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

/// <summary>Stands in for the FOSSGIS OSRM servers: counts requests and answers with an OSRM-shaped route through the requested stops.</summary>
public sealed class FakeOsrm : HttpMessageHandler
{
    private int _requests;

    public int Requests => _requests;
    public List<string> Paths { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string? Body { get; set; }
    public double SnapDistance { get; set; } = 7.5;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requests);
        var uri = request.RequestUri!;
        lock (Paths) Paths.Add(uri.AbsolutePath);

        var json = Body ?? (Status == HttpStatusCode.OK ? Route(uri) : "{\"message\":\"error\"}");
        return Task.FromResult(new HttpResponseMessage(Status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }

    /// <summary>One leg per pair of stops and one waypoint per stop, built from the coordinate list of the request.</summary>
    private string Route(Uri uri)
    {
        var stops = uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..]
            .Split(';')
            .Select(pair => pair.Split(','))
            .Select(p => new[] { double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture) })
            .ToList();

        return JsonSerializer.Serialize(new
        {
            code = "Ok",
            routes = new[]
            {
                new
                {
                    distance = 1500.4 * (stops.Count - 1),
                    duration = 1100.6 * (stops.Count - 1),
                    geometry = new { type = "LineString", coordinates = stops },
                    legs = stops.Skip(1).Select(_ => new { distance = 1500.4, duration = 1100.6 }).ToArray(),
                },
            },
            waypoints = stops.Select(s => new { location = s, distance = SnapDistance }).ToArray(),
        });
    }
}

/// <summary>The real API with the real OSRM client, whose network handler is replaced by <see cref="FakeOsrm"/>.</summary>
public sealed class RoutingApiFactory(string connectionString, Dictionary<string, string?> settings, FakeOsrm provider)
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
            services.AddHttpClient<IRoutingProvider, OsrmRoutingClient>().ConfigurePrimaryHttpMessageHandler(() => provider));
    }
}

[Collection(DatabaseCollection.Name)]
public class RoutingIntegrationTests(TestEnvironment env, InfraFixture infra) : IClassFixture<InfraFixture>
{
    private RoutingApiFactory Factory(FakeOsrm provider, string? redis = "", string? threshold = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Cache:ConnectTimeoutMs"] = "300",
            ["Routing:MinRequestInterval"] = "00:00:00",
        };
        if (redis is not null) settings["Redis:ConnectionString"] = redis.Length == 0 ? infra.RedisConnectionString : redis;
        if (threshold is not null) settings["Routing:WalkingApproachThresholdMeters"] = threshold;
        return new RoutingApiFactory(env.AppConnectionString, settings, provider);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Directions_Walking_ReturnsTheRouteThroughAllStopsOfTheRoute()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var expected = env.Catalog.Cities[0].Routes[0];   // Vilnius, history: route id 1
        var stops = expected.Places.Count;

        var response = await client.GetAsync("/api/routes/1/directions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var j = await Json(response);
        Assert.Equal(1, j.GetProperty("routeId").GetInt32());
        Assert.Equal("walking", j.GetProperty("mode").GetString());
        Assert.Equal((int)Math.Round(1500.4 * (stops - 1)), j.GetProperty("distanceMeters").GetInt32());
        Assert.Equal((int)Math.Round(1100.6 * (stops - 1)), j.GetProperty("durationSeconds").GetInt32());
        Assert.Equal(stops, j.GetProperty("coordinates").GetArrayLength());
        Assert.Equal(stops - 1, j.GetProperty("legs").GetArrayLength());
        Assert.Equal(stops, j.GetProperty("stops").GetArrayLength());
        Assert.Equal(0, j.GetProperty("skippedPlaces").GetInt32());
        Assert.False(j.GetProperty("trafficAware").GetBoolean());
        Assert.Equal("FOSSGIS OSRM", j.GetProperty("provider").GetString());
        Assert.Contains("OpenStreetMap", j.GetProperty("attribution").GetString());

        var firstLeg = j.GetProperty("legs")[0];
        var firstStop = j.GetProperty("stops")[0];
        Assert.Equal(firstStop.GetProperty("placeId").GetInt32(), firstLeg.GetProperty("fromPlaceId").GetInt32());
        Assert.Equal(1, firstStop.GetProperty("order").GetInt32());
        Assert.Equal(8, firstStop.GetProperty("walkingDistanceMeters").GetInt32());   // 7.5 rounds to the even neighbour
        Assert.False(firstStop.GetProperty("finishOnFoot").GetBoolean());

        // The provider received [lon, lat]; the API answers with [lat, lon].
        var coordinate = j.GetProperty("coordinates")[0];
        Assert.InRange(coordinate[0].GetDouble(), 40, 60);
        Assert.InRange(coordinate[1].GetDouble(), 20, 30);
        Assert.StartsWith("/routed-foot/route/v1/foot/", Assert.Single(provider.Paths));
    }

    [Fact]
    public async Task Directions_AreCachedPerMode_AndEachModeUsesItsOwnProfile()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var walking = await client.GetAsync("/api/routes/1/directions?mode=walking");
        var walkingAgain = await client.GetAsync("/api/routes/1/directions");
        Assert.Equal(1, provider.Requests);
        Assert.Equal(await walking.Content.ReadAsStringAsync(), await walkingAgain.Content.ReadAsStringAsync());

        var cycling = await client.GetAsync("/api/routes/1/directions?mode=Cycling");
        Assert.Equal(2, provider.Requests);
        var driving = await client.GetAsync("/api/routes/1/directions?mode=driving");
        Assert.Equal(3, provider.Requests);
        await client.GetAsync("/api/routes/1/directions?mode=cycling");
        await client.GetAsync("/api/routes/1/directions?mode=driving");
        Assert.Equal(3, provider.Requests);

        Assert.Equal("cycling", (await Json(cycling)).GetProperty("mode").GetString());
        Assert.Equal("driving", (await Json(driving)).GetProperty("mode").GetString());
        Assert.StartsWith("/routed-foot/route/v1/foot/", provider.Paths[0]);
        Assert.StartsWith("/routed-bike/route/v1/bike/", provider.Paths[1]);
        Assert.StartsWith("/routed-car/route/v1/driving/", provider.Paths[2]);
    }

    [Fact]
    public async Task Directions_FarSnap_FinishesOnFootOnlyForCyclingAndDriving()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm { SnapDistance = 180 };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var walking = await Json(await client.GetAsync("/api/routes/1/directions?mode=walking"));
        var cycling = await Json(await client.GetAsync("/api/routes/1/directions?mode=cycling"));

        Assert.All(walking.GetProperty("stops").EnumerateArray(), s => Assert.False(s.GetProperty("finishOnFoot").GetBoolean()));
        Assert.All(cycling.GetProperty("stops").EnumerateArray(), s =>
        {
            Assert.True(s.GetProperty("finishOnFoot").GetBoolean());
            Assert.Equal(180, s.GetProperty("walkingDistanceMeters").GetInt32());
        });
    }

    [Theory]
    [InlineData("bike")]
    [InlineData("flying")]
    [InlineData("walking,driving")]
    public async Task Directions_InvalidMode_Returns400WithoutCallingTheProvider(string mode)
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/routes/1/directions?mode={Uri.EscapeDataString(mode)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await Json(response)).GetProperty("errors");
        Assert.Contains("walking, cycling, driving", Assert.Single(errors.GetProperty("mode").EnumerateArray()).GetString());
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task Directions_UnknownRoute_Returns404WithoutCallingTheProvider()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/routes/99999/directions");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Route not found", (await Json(response)).GetProperty("detail").GetString());
        Assert.Equal(0, provider.Requests);
    }

    [Theory]
    [InlineData("/api/routes/0/directions")]
    [InlineData("/api/routes/-1/directions")]
    public async Task Directions_NonPositiveId_Returns400(string url)
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(0, provider.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Directions_ProviderError_Returns503AndTheCatalogKeepsWorking(HttpStatusCode status)
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm { Status = status };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/routes/1/directions");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(503, (await Json(response)).GetProperty("status").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes/1")).StatusCode);

        // A failure is not cached: the next request asks the provider again.
        provider.Status = HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes/1/directions")).StatusCode);
        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public async Task Directions_MalformedProviderPayload_Returns503()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm { Body = """{"code":"Ok","routes":[],"waypoints":[]}""" };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/routes/1/directions");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Directions_ProviderNoRoute_Returns404NoRoute()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm
        {
            Status = HttpStatusCode.BadRequest,
            Body = """{"code":"NoRoute","message":"Impossible route between points"}""",
        };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/routes/1/directions?mode=driving");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var j = await Json(response);
        Assert.Equal("No Route", j.GetProperty("title").GetString());
        Assert.Contains("driving", j.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Directions_RedisUnreachable_IsServedDirectlyFromTheProvider()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: "127.0.0.1:1,abortConnect=false,connectTimeout=200");
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes/1/directions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes/1/directions")).StatusCode);
        Assert.Equal(2, provider.Requests);
    }
}
