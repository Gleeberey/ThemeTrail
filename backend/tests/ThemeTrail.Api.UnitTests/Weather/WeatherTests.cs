using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Controllers;
using ThemeTrail.Api.UnitTests.Support;
using ThemeTrail.Api.Weather;

namespace ThemeTrail.Api.UnitTests.Weather;

/// <summary>Payloads shaped like real Open-Meteo answers (https://open-meteo.com/en/docs).</summary>
internal static class OpenMeteoSamples
{
    public static string Forecast(
        int currentCode = 3, double apparent = -2.5, int? currentProbability = 10, double wind = 12.4,
        int[]? hourlyCodes = null, int?[]? probabilities = null) =>
        JsonSerializer.Serialize(new
        {
            latitude = 54.6875,
            longitude = 25.28,
            utc_offset_seconds = 7200,
            timezone = "Europe/Vilnius",
            timezone_abbreviation = "GMT+2",
            current = new
            {
                time = "2026-12-09T17:00",
                interval = 900,
                temperature_2m = 1.2,
                apparent_temperature = apparent,
                precipitation_probability = currentProbability,
                weather_code = currentCode,
                wind_speed_10m = wind,
                is_day = 0,
            },
            hourly = new
            {
                time = new[] { "2026-12-09T17:00", "2026-12-09T18:00", "2026-12-09T19:00" },
                temperature_2m = new double[] { 1.2, 0.8, 0.1 },
                precipitation_probability = probabilities ?? [10, 15, 20],
                weather_code = hourlyCodes ?? [3, 3, 2],
                wind_speed_10m = new double[] { 12.4, 11.0, 9.7 },
                is_day = new[] { 1, 0, 0 },
            },
        });

    public static ProviderCurrent Current(int code = 0, double apparent = 15, int? probability = 0, double wind = 5) =>
        new("2026-12-09T12:00", apparent + 1, apparent, probability, wind, code, IsDay: true);

    public static ProviderHour Hour(int code = 0, int? probability = 0) =>
        new("2026-12-09T13:00", 15, probability, 5, code);
}

internal sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        return respond(request, cancellationToken);
    }

    public static StubHandler Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));
}

public class OpenMeteoClientTests
{
    private static (OpenMeteoClient Client, StubHandler Handler, TestLogger<OpenMeteoClient> Log) Create(
        StubHandler handler, TimeSpan? timeout = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.open-meteo.com/") };
        if (timeout is { } t) http.Timeout = t;
        var log = new TestLogger<OpenMeteoClient>();
        return (new OpenMeteoClient(http, log), handler, log);
    }

    [Fact]
    public async Task GetForecast_ParsesCurrentAndHourlyValues()
    {
        var (client, handler, _) = Create(StubHandler.Json(OpenMeteoSamples.Forecast()));

        var forecast = await client.GetForecastAsync(54.687157m, 25.279652m, 12, CancellationToken.None);

        Assert.Equal("Europe/Vilnius", forecast.Timezone);
        Assert.Equal(7200, forecast.UtcOffsetSeconds);
        Assert.Equal("2026-12-09T17:00", forecast.Current.Time);
        Assert.Equal(1.2, forecast.Current.Temperature);
        Assert.Equal(-2.5, forecast.Current.ApparentTemperature);
        Assert.Equal(10, forecast.Current.PrecipitationProbability);
        Assert.Equal(3, forecast.Current.WeatherCode);
        Assert.False(forecast.Current.IsDay);
        Assert.Equal(3, forecast.Hourly.Count);
        Assert.Equal(new[] { 10, 15, 20 }, forecast.Hourly.Select(h => h.PrecipitationProbability!.Value));
        Assert.Equal(new bool?[] { true, false, false }, forecast.Hourly.Select(h => h.IsDay));
        var uri = Assert.Single(handler.Requests);
        Assert.Contains("hourly=temperature_2m,precipitation_probability,weather_code,wind_speed_10m,is_day", uri.Query);
        Assert.Contains("latitude=54.687157&longitude=25.279652", uri.Query);
        Assert.Contains("timezone=auto", uri.Query);
        Assert.Contains("forecast_hours=12", uri.Query);
    }

    [Fact]
    public async Task GetForecast_WithoutHourlyDaylight_LeavesItUnknown()
    {
        var json = OpenMeteoSamples.Forecast().Replace(",\"is_day\":[1,0,0]", "");
        Assert.DoesNotContain("[1,0,0]", json);
        var (client, _, _) = Create(StubHandler.Json(json));

        var forecast = await client.GetForecastAsync(1m, 1m, 3, CancellationToken.None);

        Assert.All(forecast.Hourly, h => Assert.Null(h.IsDay));
    }

    [Fact]
    public async Task GetForecast_DaylightArrayOfAnotherLength_IsRejected()
    {
        var json = OpenMeteoSamples.Forecast().Replace("\"is_day\":[1,0,0]", "\"is_day\":[1,0]");
        var (client, _, _) = Create(StubHandler.Json(json));

        await Assert.ThrowsAsync<WeatherUnavailableException>(() => client.GetForecastAsync(1m, 1m, 3, CancellationToken.None));
    }

    [Fact]
    public void BuildRequestUri_UsesInvariantCultureForCoordinates()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU"); // decimal comma
            var uri = OpenMeteoClient.BuildRequestUri(48.8566m, 2.3522m, 6);
            Assert.Contains("latitude=48.8566&longitude=2.3522", uri);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task GetForecast_MissingProbabilityAndHourWithoutTemperature_AreNotInvented()
    {
        var json = OpenMeteoSamples.Forecast(currentProbability: null, probabilities: [null, 15, 20])
            .Replace("\"temperature_2m\":[1.2,0.8,0.1]", "\"temperature_2m\":[1.2,null,0.1]");
        var (client, _, _) = Create(StubHandler.Json(json));

        var forecast = await client.GetForecastAsync(1m, 1m, 3, CancellationToken.None);

        Assert.Null(forecast.Current.PrecipitationProbability);
        Assert.Equal(2, forecast.Hourly.Count);
        Assert.Null(forecast.Hourly[0].PrecipitationProbability);
        Assert.Equal("2026-12-09T19:00", forecast.Hourly[1].Time);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "answered 500")]
    [InlineData(HttpStatusCode.BadRequest, "answered 400")]
    [InlineData(HttpStatusCode.TooManyRequests, "rate limit")]
    public async Task GetForecast_ErrorStatus_ThrowsUnavailable(HttpStatusCode status, string expected)
    {
        var (client, _, log) = Create(StubHandler.Json("{\"error\":true,\"reason\":\"x\"}", status));

        var ex = await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => client.GetForecastAsync(1m, 1m, 3, CancellationToken.None));

        Assert.Contains(expected, ex.Message);
        Assert.Contains(log.Entries, e => e.Message.Contains(((int)status).ToString(CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"timezone\":\"Europe/Vilnius\",\"utc_offset_seconds\":0,\"current\":{\"time\":\"t\",\"temperature_2m\":1,\"apparent_temperature\":1,\"weather_code\":0,\"wind_speed_10m\":1,\"is_day\":1},\"hourly\":{\"time\":[\"a\",\"b\"],\"temperature_2m\":[1],\"precipitation_probability\":[1,2],\"weather_code\":[0,0],\"wind_speed_10m\":[1,1]}}")]
    public async Task GetForecast_InvalidPayload_ThrowsUnavailable(string json)
    {
        var (client, _, _) = Create(StubHandler.Json(json));

        var ex = await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => client.GetForecastAsync(1m, 1m, 3, CancellationToken.None));

        Assert.Contains("invalid payload", ex.Message);
    }

    [Fact]
    public async Task GetForecast_Timeout_ThrowsUnavailable()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var (client, _, log) = Create(handler, TimeSpan.FromMilliseconds(100));

        var ex = await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => client.GetForecastAsync(1m, 1m, 3, CancellationToken.None));

        Assert.Contains("did not answer in time", ex.Message);
        Assert.Contains(log.Entries, e => e.Message.Contains("timed out"));
    }

    [Fact]
    public async Task GetForecast_TimeoutWhileReadingBody_ThrowsUnavailable()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new SlowForecastStream()),
        }));
        var (client, _, _) = Create(handler, TimeSpan.FromMilliseconds(100));

        var ex = await Assert.ThrowsAsync<WeatherUnavailableException>(() =>
            client.GetForecastAsync(1m, 1m, 3, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Contains("did not answer in time", ex.Message);
    }

    private sealed class SlowForecastStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return 0;
        }
    }

    [Fact]
    public async Task GetForecast_NetworkError_ThrowsUnavailable()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("connection refused"));
        var (client, _, _) = Create(handler);

        var ex = await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => client.GetForecastAsync(1m, 1m, 3, CancellationToken.None));

        Assert.Contains("unreachable", ex.Message);
    }

    [Fact]
    public async Task GetForecast_CallerCancellation_IsNotReportedAsUnavailable()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var (client, _, _) = Create(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetForecastAsync(1m, 1m, 3, cts.Token));
    }
}

public class WeatherCodesTests
{
    [Theory]
    [InlineData(0, "Ясно", WeatherKinds.Clear)]
    [InlineData(2, "Переменная облачность", WeatherKinds.PartlyCloudy)]
    [InlineData(45, "Туман", WeatherKinds.Fog)]
    [InlineData(63, "Дождь", WeatherKinds.Rain)]
    [InlineData(75, "Сильный снегопад", WeatherKinds.Snow)]
    [InlineData(95, "Гроза", WeatherKinds.Thunderstorm)]
    public void KnownCodes_HaveRussianDescriptionAndKind(int code, string description, string kind)
    {
        Assert.Equal(description, WeatherCodes.Describe(code));
        Assert.Equal(kind, WeatherCodes.Kind(code));
        Assert.True(WeatherCodes.IsKnown(code));
    }

    [Fact]
    public void UnknownCode_IsReportedAsUnknown()
    {
        Assert.False(WeatherCodes.IsKnown(42));
        Assert.Equal(WeatherKinds.Unknown, WeatherCodes.Kind(42));
        Assert.Equal("Нет данных о погоде", WeatherCodes.Describe(42));
    }
}

public class WalkingAdviceTests
{
    [Fact]
    public void Thunderstorm_InTheNextHours_TakesPrecedence() =>
        Assert.Contains("гроза", WalkingAdvice.For(OpenMeteoSamples.Current(code: 61), [OpenMeteoSamples.Hour(95)]));

    [Fact]
    public void LikelyPrecipitation_SuggestsAnUmbrella() =>
        Assert.Contains("зонт", WalkingAdvice.For(OpenMeteoSamples.Current(code: 3), [OpenMeteoSamples.Hour(3, probability: 60)]));

    [Fact]
    public void PrecipitationJustBelowThreshold_IsNotWet() =>
        Assert.Contains("хорошее время", WalkingAdvice.For(OpenMeteoSamples.Current(code: 3), [OpenMeteoSamples.Hour(3, probability: 59)]));

    [Fact]
    public void Snow_SuggestsSuitableShoes() =>
        Assert.Contains("снег", WalkingAdvice.For(OpenMeteoSamples.Current(code: 73), []));

    [Fact]
    public void PrecipitationLaterThanLookAhead_IsIgnored()
    {
        var hours = Enumerable.Repeat(OpenMeteoSamples.Hour(0), WalkingAdvice.LookAheadHours).Append(OpenMeteoSamples.Hour(65)).ToList();
        Assert.Contains("хорошее время", WalkingAdvice.For(OpenMeteoSamples.Current(), hours));
    }

    [Theory]
    [InlineData(40, 15, "ветер")]
    [InlineData(5, -10, "холодно")]
    [InlineData(5, 30, "Жарко")]
    public void WindColdAndHeat_AtTheirThresholds(double wind, double apparent, string expected) =>
        Assert.Contains(expected, WalkingAdvice.For(OpenMeteoSamples.Current(wind: wind, apparent: apparent), []));

    [Fact]
    public void Fog_WarnsAboutVisibility() =>
        Assert.Contains("Туман", WalkingAdvice.For(OpenMeteoSamples.Current(code: 45), []));

    [Fact]
    public void UnknownWeatherCode_GivesNoAdvice() =>
        Assert.Null(WalkingAdvice.For(OpenMeteoSamples.Current(code: 42), []));
}

public class WeatherServiceMapTests
{
    [Fact]
    public void Map_TranslatesCodesAndKeepsAttribution()
    {
        var forecast = new ProviderForecast("Europe/Paris", 3600,
            OpenMeteoSamples.Current(code: 2), [OpenMeteoSamples.Hour(61, probability: 80)]);
        var at = DateTimeOffset.Parse("2026-12-09T10:00:00Z", CultureInfo.InvariantCulture);

        var dto = WeatherService.Map(7, forecast, at);

        Assert.Equal(7, dto.CityId);
        Assert.Equal("Europe/Paris", dto.Timezone);
        Assert.Equal("Переменная облачность", dto.Current.Description);
        Assert.Equal(WeatherKinds.PartlyCloudy, dto.Current.Kind);
        var hour = Assert.Single(dto.Hourly);
        Assert.Equal(WeatherKinds.Rain, hour.Kind);
        Assert.Equal(80, hour.PrecipitationProbability);
        Assert.Contains("зонт", dto.WalkingAdvice);
        Assert.Equal(at, dto.FetchedAtUtc);
        Assert.Equal("CC BY 4.0", dto.Source.License);
        Assert.Equal("https://open-meteo.com/", dto.Source.Url);
    }
}

public class WeatherControllerTests
{
    private static WeatherDto Sample() => WeatherService.Map(1,
        new ProviderForecast("Europe/Vilnius", 7200, OpenMeteoSamples.Current(), [OpenMeteoSamples.Hour()]),
        DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task GetWeather_Found_ReturnsOk()
    {
        var service = Substitute.For<IWeatherService>();
        service.GetWeatherAsync(1, Arg.Any<CancellationToken>()).Returns(new WeatherLookup(WeatherLookupStatus.Found, Sample()));

        var result = await new WeatherController(service).WithContext().GetWeather(1, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(1, Assert.IsType<WeatherDto>(ok.Value).CityId);
    }

    [Theory]
    [InlineData(WeatherLookupStatus.CityNotFound, "City not found")]
    [InlineData(WeatherLookupStatus.CityWithoutCoordinates, "No coordinates")]
    public async Task GetWeather_MissingCityOrCoordinates_ReturnsNotFound(WeatherLookupStatus status, string detail)
    {
        var service = Substitute.For<IWeatherService>();
        service.GetWeatherAsync(5, Arg.Any<CancellationToken>()).Returns(new WeatherLookup(status));

        var result = await new WeatherController(service).WithContext().GetWeather(5, CancellationToken.None);

        Assert.Contains(detail, ControllerTestHelper.AssertNotFound(result.Result).Detail);
    }

    [Fact]
    public async Task GetWeather_ProviderUnavailable_Returns503()
    {
        var service = Substitute.For<IWeatherService>();
        service.GetWeatherAsync(1, Arg.Any<CancellationToken>()).ThrowsAsync(new WeatherUnavailableException("down"));

        var result = await new WeatherController(service).WithContext().GetWeather(1, CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
        Assert.Equal("Weather data are temporarily unavailable.", Assert.IsType<ProblemDetails>(objectResult.Value).Detail);
    }
}
