using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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

    private async Task<List<(int Id, int CityId)>> PlacesWithCoordinatesAsync()
    {
        await using var admin = new NpgsqlConnection(env.AdminConnectionString);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT id, city_id FROM places WHERE latitude IS NOT NULL ORDER BY city_id, id", admin);
        await using var reader = await cmd.ExecuteReaderAsync();
        var list = new List<(int, int)>();
        while (await reader.ReadAsync()) list.Add((reader.GetInt32(0), reader.GetInt32(1)));
        return list;
    }

    private async Task<(List<int> SameCity, int OtherCity)> TwoCitiesAsync()
    {
        var places = await PlacesWithCoordinatesAsync();
        var first = places[0].CityId;
        return (places.Where(p => p.CityId == first).Take(3).Select(p => p.Id).ToList(),
            places.First(p => p.CityId != first).Id);
    }

    [Fact]
    public async Task PlacesDirections_ReturnsTheRouteThroughPlacesInTheRequestedOrder()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();
        var requested = new[] { ids[2], ids[0], ids[1] };

        var response = await client.GetAsync($"/api/places/directions?ids={string.Join(',', requested)}&mode=cycling");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var j = await Json(response);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("routeId").ValueKind);
        Assert.Equal("cycling", j.GetProperty("mode").GetString());
        Assert.Equal(2, j.GetProperty("legs").GetArrayLength());
        Assert.Equal(requested, j.GetProperty("stops").EnumerateArray().Select(s => s.GetProperty("placeId").GetInt32()));
        Assert.Equal(requested[1], j.GetProperty("legs")[0].GetProperty("toPlaceId").GetInt32());
        Assert.Equal(0, j.GetProperty("skippedPlaces").GetInt32());
        Assert.False(j.GetProperty("trafficAware").GetBoolean());
        Assert.Equal("FOSSGIS OSRM", j.GetProperty("provider").GetString());
        Assert.StartsWith("/routed-bike/route/v1/bike/", Assert.Single(provider.Paths));
    }

    [Fact]
    public async Task PlacesDirections_SecondIdenticalRequest_IsServedFromTheCache()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();
        var url = $"/api/places/directions?ids={ids[0]},{ids[1]}";

        var first = await client.GetAsync(url);
        var second = await client.GetAsync(url);

        Assert.Equal(1, provider.Requests);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?ids=1")]
    [InlineData("?ids=1,1")]
    [InlineData("?ids=1,x")]
    [InlineData("?ids=0,1")]
    [InlineData("?ids=1,2,3,4,5,6,7,8,9,10,11,12,13")]
    public async Task PlacesDirections_InvalidIds_Returns400WithoutCallingTheProvider(string query)
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/places/directions" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await Json(response)).GetProperty("errors").TryGetProperty("ids", out _));
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task PlacesDirections_InvalidMode_Returns400()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/places/directions?ids=1,2&mode=flying");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await Json(response)).GetProperty("errors");
        Assert.Contains("walking, cycling, driving", Assert.Single(errors.GetProperty("mode").EnumerateArray()).GetString());
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task PlacesDirections_UnknownPlace_Returns404()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();

        var response = await client.GetAsync($"/api/places/directions?ids={ids[0]},99999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Place not found", (await Json(response)).GetProperty("detail").GetString());
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task PlacesDirections_PlacesOfDifferentCities_Returns422()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();
        var (ids, other) = await TwoCitiesAsync();

        var response = await client.GetAsync($"/api/places/directions?ids={ids[0]},{other}");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("All places must belong to the same city", (await Json(response)).GetProperty("detail").GetString());
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task PlacesDirections_PlaceWithoutCoordinates_Returns422()
    {
        var (ids, _) = await TwoCitiesAsync();
        await using var admin = new NpgsqlConnection(env.AdminConnectionString);
        await admin.OpenAsync();
        await using var insert = new NpgsqlCommand(
            "INSERT INTO places (city_id, name, description, address) " +
            "SELECT city_id, 'No Coordinates Test Place', 'd', 'a' FROM places WHERE id = @id RETURNING id", admin);
        insert.Parameters.AddWithValue("id", ids[0]);
        var placeId = (int)(await insert.ExecuteScalarAsync())!;
        try
        {
            var provider = new FakeOsrm();
            await using var factory = Factory(provider, redis: null);
            using var client = factory.CreateClient();

            var response = await client.GetAsync($"/api/places/directions?ids={ids[0]},{placeId}");

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal($"Place {placeId} has no coordinates", (await Json(response)).GetProperty("detail").GetString());
            Assert.Equal(0, provider.Requests);
        }
        finally
        {
            await using var delete = new NpgsqlCommand("DELETE FROM places WHERE id = @id", admin);
            delete.Parameters.AddWithValue("id", placeId);
            await delete.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PlacesDirections_ProviderNoRoute_Returns404NoRoute()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm
        {
            Status = HttpStatusCode.BadRequest,
            Body = """{"code":"NoRoute","message":"Impossible route between points"}""",
        };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();

        var response = await client.GetAsync($"/api/places/directions?ids={ids[0]},{ids[1]}&mode=driving");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("No Route", (await Json(response)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task PlacesDirections_ProviderError_Returns503()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOsrm { Status = HttpStatusCode.InternalServerError };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();

        var response = await client.GetAsync($"/api/places/directions?ids={ids[0]},{ids[1]}");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Directions are temporarily unavailable.", (await Json(response)).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task PlacesDirections_DoesNotCollideWithPlaceById()
    {
        var provider = new FakeOsrm();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();
        var (ids, _) = await TwoCitiesAsync();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/places/{ids[0]}")).StatusCode);
    }
}
