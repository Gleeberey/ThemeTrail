namespace ThemeTrail.Api.Weather;

/// <summary>
/// Settings of the weather integration (section <c>Weather</c>). The defaults target the free Open-Meteo
/// forecast API, which needs no API key; the values are bound at start-up and can be overridden by
/// environment variables (for example <c>Weather__TimeoutSeconds</c>).
/// </summary>
public sealed class WeatherOptions
{
    public const string SectionName = "Weather";

    /// <summary>Base address of the Open-Meteo API (<c>Weather:BaseUrl</c>).</summary>
    public string BaseUrl { get; set; } = "https://api.open-meteo.com/";

    /// <summary>Upper bound for one forecast request; a slow provider must not hold the API (<c>Weather:TimeoutSeconds</c>).</summary>
    public int TimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// How long a forecast is served from Redis (<c>Weather:CacheTtl</c>). Open-Meteo updates current
    /// conditions every 15 minutes, so a shorter lifetime would only add requests.
    /// </summary>
    public TimeSpan CacheTtl { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Number of hourly forecast entries returned, starting with the current hour (<c>Weather:ForecastHours</c>).</summary>
    public int ForecastHours { get; set; } = 12;
}
