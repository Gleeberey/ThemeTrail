using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ThemeTrail.Api.Weather;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>Stands in for the Open-Meteo server: counts requests and answers with a recorded-shape payload.</summary>
public sealed class FakeOpenMeteo : HttpMessageHandler
{
    private int _requests;

    public int Requests => _requests;
    public List<string> Queries { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public const string Payload = """
        {"latitude":54.6875,"longitude":25.28,"utc_offset_seconds":7200,"timezone":"Europe/Vilnius",
         "timezone_abbreviation":"GMT+2",
         "current":{"time":"2026-12-09T17:00","interval":900,"temperature_2m":1.2,"apparent_temperature":-2.5,
                    "precipitation_probability":10,"weather_code":3,"wind_speed_10m":12.4,"is_day":0},
         "hourly":{"time":["2026-12-09T17:00","2026-12-09T18:00"],"temperature_2m":[1.2,0.8],
                   "precipitation_probability":[10,70],"weather_code":[3,61],"wind_speed_10m":[12.4,11.0],"is_day":[0,0]}}
        """;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requests);
        lock (Queries) Queries.Add(request.RequestUri!.Query);
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
        return new HttpResponseMessage(Status)
        {
            Content = new StringContent(Status == HttpStatusCode.OK ? Payload : "{\"error\":true}", Encoding.UTF8, "application/json"),
        };
    }
}

/// <summary>The real API with the real Open-Meteo client, whose network handler is replaced by <see cref="FakeOpenMeteo"/>.</summary>
public sealed class WeatherApiFactory(string connectionString, Dictionary<string, string?> settings, FakeOpenMeteo provider)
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
            services.AddHttpClient<IWeatherProvider, OpenMeteoClient>().ConfigurePrimaryHttpMessageHandler(() => provider));
    }
}

[Collection(DatabaseCollection.Name)]
public class WeatherIntegrationTests(TestEnvironment env, InfraFixture infra) : IClassFixture<InfraFixture>
{
    private WeatherApiFactory Factory(FakeOpenMeteo provider, string? redis = "", string? timeoutSeconds = null)
    {
        var settings = new Dictionary<string, string?> { ["Cache:ConnectTimeoutMs"] = "300" };
        if (redis is not null) settings["Redis:ConnectionString"] = redis.Length == 0 ? infra.RedisConnectionString : redis;
        if (timeoutSeconds is not null) settings["Weather:TimeoutSeconds"] = timeoutSeconds;
        return new WeatherApiFactory(env.AppConnectionString, settings, provider);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Weather_FirstRequestMissesThenRedisServesTheCachedForecast()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOpenMeteo();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var first = await client.GetAsync("/api/weather?cityId=1");
        var second = await client.GetAsync("/api/weather?cityId=1");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, provider.Requests);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());

        var j = await Json(first);
        Assert.Equal(1, j.GetProperty("cityId").GetInt32());
        Assert.Equal("Europe/Vilnius", j.GetProperty("timezone").GetString());
        Assert.Equal("Пасмурно", j.GetProperty("current").GetProperty("description").GetString());
        Assert.Equal(-2.5, j.GetProperty("current").GetProperty("apparentTemperature").GetDouble());
        Assert.Equal(2, j.GetProperty("hourly").GetArrayLength());
        Assert.Equal("rain", j.GetProperty("hourly")[1].GetProperty("kind").GetString());
        Assert.False(j.GetProperty("hourly")[1].GetProperty("isDay").GetBoolean());
        Assert.Contains("зонт", j.GetProperty("walkingAdvice").GetString());
        Assert.Equal("CC BY 4.0", j.GetProperty("source").GetProperty("license").GetString());

        // The coordinates of the city come from the database.
        var city = env.Catalog.Cities.Single(c => c.Name == "Vilnius");
        Assert.Contains(FormattableString.Invariant($"latitude={Math.Round(city.Latitude!.Value, 6):0.######}"), Assert.Single(provider.Queries));
    }

    [Fact]
    public async Task Weather_IsCachedPerCity()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOpenMeteo();
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=2")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=2")).StatusCode);

        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public async Task Weather_ExpiredEntry_IsFetchedAgain()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOpenMeteo();
        await using var factory = new WeatherApiFactory(env.AppConnectionString, new()
        {
            ["Redis:ConnectionString"] = infra.RedisConnectionString,
            ["Weather:CacheTtl"] = "00:00:01",
        }, provider);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/weather?cityId=1");
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        await client.GetAsync("/api/weather?cityId=1");

        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public async Task Weather_RedisUnreachable_IsServedDirectlyFromTheProvider()
    {
        var provider = new FakeOpenMeteo();
        await using var factory = Factory(provider, redis: "127.0.0.1:1,abortConnect=false,connectTimeout=200");
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=1")).StatusCode);
        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public async Task Weather_ProviderError_Returns503AndTheCatalogKeepsWorking()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOpenMeteo { Status = HttpStatusCode.InternalServerError };
        await using var factory = Factory(provider);
        using var client = factory.CreateClient();

        var weather = await client.GetAsync("/api/weather?cityId=1");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, weather.StatusCode);
        Assert.Equal("application/problem+json", weather.Content.Headers.ContentType?.MediaType);
        Assert.Equal(503, (await Json(weather)).GetProperty("status").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/cities")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes?cityId=1")).StatusCode);

        // A failure is not cached: the next request asks the provider again.
        provider.Status = HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/weather?cityId=1")).StatusCode);
        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public async Task Weather_ProviderTimeout_Returns503WithinTheConfiguredTimeout()
    {
        await infra.FlushRedisAsync();
        var provider = new FakeOpenMeteo { Delay = TimeSpan.FromSeconds(20) };
        await using var factory = Factory(provider, timeoutSeconds: "1");
        using var client = factory.CreateClient();

        var watch = Stopwatch.StartNew();
        var response = await client.GetAsync("/api/weather?cityId=1");
        watch.Stop();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"took {watch.Elapsed}");
    }

    [Theory]
    [InlineData("/api/weather")]
    [InlineData("/api/weather?cityId=0")]
    [InlineData("/api/weather?cityId=-3")]
    [InlineData("/api/weather?cityId=abc")]
    [InlineData("/api/weather?cityId=2147483648")]
    public async Task Weather_InvalidCityId_Returns400WithoutCallingTheProvider(string url)
    {
        var provider = new FakeOpenMeteo();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task Weather_UnknownCity_Returns404()
    {
        var provider = new FakeOpenMeteo();
        await using var factory = Factory(provider, redis: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/weather?cityId=99999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public async Task Weather_CityWithoutCoordinates_Returns404()
    {
        await using var admin = new NpgsqlConnection(env.AdminConnectionString);
        await admin.OpenAsync();
        int cityId;
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO cities (name, country_code) VALUES ('Weatherless Test City', 'XX') RETURNING id", admin))
        {
            cityId = (int)(await insert.ExecuteScalarAsync())!;
        }

        try
        {
            var provider = new FakeOpenMeteo();
            await using var factory = Factory(provider, redis: null);
            using var client = factory.CreateClient();

            var response = await client.GetAsync($"/api/weather?cityId={cityId}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains("No coordinates", (await Json(response)).GetProperty("detail").GetString());
            Assert.Equal(0, provider.Requests);
        }
        finally
        {
            await using var delete = new NpgsqlCommand("DELETE FROM cities WHERE id = @id", admin);
            delete.Parameters.AddWithValue("id", cityId);
            await delete.ExecuteNonQueryAsync();
        }
    }
}
