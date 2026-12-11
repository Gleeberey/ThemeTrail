using System.Globalization;
using System.Net;
using System.Text.Json;

namespace ThemeTrail.Api.Weather;

/// <summary>Forecast as received from the provider, before it is shaped for the API.</summary>
public sealed record ProviderForecast(
    string Timezone,
    int UtcOffsetSeconds,
    ProviderCurrent Current,
    IReadOnlyList<ProviderHour> Hourly);

public sealed record ProviderCurrent(
    string Time, double Temperature, double ApparentTemperature, int? PrecipitationProbability,
    double WindSpeed, int WeatherCode, bool IsDay);

public sealed record ProviderHour(
    string Time, double Temperature, int? PrecipitationProbability, double WindSpeed, int WeatherCode,
    bool? IsDay = null);

/// <summary>The weather provider could not deliver a usable forecast (timeout, HTTP error, invalid payload).</summary>
public sealed class WeatherUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Source of weather forecasts by coordinates.</summary>
public interface IWeatherProvider
{
    /// <exception cref="WeatherUnavailableException">The provider failed or answered with unusable data.</exception>
    Task<ProviderForecast> GetForecastAsync(
        decimal latitude, decimal longitude, int hours, CancellationToken cancellationToken);
}

/// <summary>
/// Typed HTTP client of the free Open-Meteo forecast API (no API key; non-commercial use, fewer than
/// 10 000 calls a day; data under CC BY 4.0). Units are the API defaults: °C, km/h and %.
/// </summary>
public sealed class OpenMeteoClient(HttpClient http, ILogger<OpenMeteoClient> logger) : IWeatherProvider
{
    public const string ProviderName = "Open-Meteo";

    private const string CurrentVariables =
        "temperature_2m,apparent_temperature,precipitation_probability,weather_code,wind_speed_10m,is_day";

    private const string HourlyVariables = "temperature_2m,precipitation_probability,weather_code,wind_speed_10m,is_day";

    public static string BuildRequestUri(decimal latitude, decimal longitude, int hours) =>
        string.Create(CultureInfo.InvariantCulture,
            $"v1/forecast?latitude={latitude:0.######}&longitude={longitude:0.######}&current={CurrentVariables}"
            + $"&hourly={HourlyVariables}&timezone=auto&forecast_hours={hours}");

    public async Task<ProviderForecast> GetForecastAsync(
        decimal latitude, decimal longitude, int hours, CancellationToken cancellationToken)
    {
        var uri = BuildRequestUri(latitude, longitude, hours);
        // HttpClient.Timeout stops at the headers with ResponseHeadersRead.
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(http.Timeout);

        try
        {
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Weather provider {Provider} answered {StatusCode}",
                    ProviderName, (int)response.StatusCode);
                throw new WeatherUnavailableException(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "The weather provider rate limit is reached."
                    : $"The weather provider answered {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(requestTimeout.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: requestTimeout.Token);
            return Parse(document.RootElement);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Weather provider {Provider} timed out after {TimeoutSeconds} s",
                ProviderName, http.Timeout.TotalSeconds);
            throw new WeatherUnavailableException("The weather provider did not answer in time.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            logger.LogWarning(ex, "Weather provider {Provider} is unreachable", ProviderName);
            throw new WeatherUnavailableException("The weather provider is unreachable.", ex);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            logger.LogWarning(ex, "Weather provider {Provider} returned an invalid payload", ProviderName);
            throw new WeatherUnavailableException("The weather provider returned an invalid payload.", ex);
        }
    }

    /// <summary>Maps the Open-Meteo JSON; throws on missing or inconsistent fields.</summary>
    public static ProviderForecast Parse(JsonElement root)
    {
        var current = root.GetProperty("current");
        var parsedCurrent = new ProviderCurrent(
            current.GetProperty("time").GetString() ?? throw new FormatException("current.time is null"),
            current.GetProperty("temperature_2m").GetDouble(),
            current.GetProperty("apparent_temperature").GetDouble(),
            NullableInt(current, "precipitation_probability"),
            current.GetProperty("wind_speed_10m").GetDouble(),
            current.GetProperty("weather_code").GetInt32(),
            current.GetProperty("is_day").GetInt32() == 1);

        var hourly = root.GetProperty("hourly");
        var times = hourly.GetProperty("time");
        var temperatures = hourly.GetProperty("temperature_2m");
        var probabilities = hourly.GetProperty("precipitation_probability");
        var codes = hourly.GetProperty("weather_code");
        var winds = hourly.GetProperty("wind_speed_10m");
        var count = times.GetArrayLength();
        if (new[] { temperatures, probabilities, codes, winds }.Any(a => a.GetArrayLength() != count))
            throw new FormatException("The hourly arrays have different lengths.");
        // Day or night decides between a sun and a moon icon; without it the icon stays neutral.
        JsonElement? days = hourly.TryGetProperty("is_day", out var isDay) ? isDay : null;
        if (days is { } d && d.GetArrayLength() != count)
            throw new FormatException("The hourly arrays have different lengths.");

        var hours = new List<ProviderHour>(count);
        for (var i = 0; i < count; i++)
        {
            // An hour without temperature or weather code is not shown rather than invented.
            if (temperatures[i].ValueKind != JsonValueKind.Number || codes[i].ValueKind != JsonValueKind.Number) continue;
            hours.Add(new ProviderHour(
                times[i].GetString() ?? throw new FormatException("hourly.time contains null"),
                temperatures[i].GetDouble(),
                probabilities[i].ValueKind == JsonValueKind.Number ? probabilities[i].GetInt32() : null,
                winds[i].ValueKind == JsonValueKind.Number ? winds[i].GetDouble() : 0,
                codes[i].GetInt32(),
                days is { } day && day[i].ValueKind == JsonValueKind.Number ? day[i].GetInt32() == 1 : null));
        }

        return new ProviderForecast(
            root.GetProperty("timezone").GetString() ?? throw new FormatException("timezone is null"),
            root.GetProperty("utc_offset_seconds").GetInt32(),
            parsedCurrent,
            hours);
    }

    private static int? NullableInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
}
