namespace ThemeTrail.Api.DTOs;

/// <summary>Current weather and hourly forecast of a city.</summary>
/// <param name="CityId">City the forecast belongs to.</param>
/// <param name="Timezone">IANA time zone of the city, for example "Europe/Vilnius".</param>
/// <param name="UtcOffsetSeconds">Offset of the city's local time from UTC at the time of the forecast.</param>
/// <param name="Current">Conditions at the moment of the forecast.</param>
/// <param name="Hourly">Forecast for the next hours, starting with the current hour (local times).</param>
/// <param name="WalkingAdvice">Short, non-binding hint about walking conditions; null when the data do not allow one.</param>
/// <param name="FetchedAtUtc">When the forecast was received from the provider (it is cached for a few minutes).</param>
/// <param name="Source">Provider attribution that clients must display next to the data.</param>
public record WeatherDto(
    int CityId,
    string Timezone,
    int UtcOffsetSeconds,
    CurrentWeatherDto Current,
    IReadOnlyList<HourlyWeatherDto> Hourly,
    string? WalkingAdvice,
    DateTimeOffset FetchedAtUtc,
    WeatherSourceDto Source,
    string? WalkingAdviceCode = null
);

/// <param name="Time">Local time of the observation in the city ("2026-12-09T17:00").</param>
/// <param name="Temperature">Air temperature at 2 m, °C.</param>
/// <param name="ApparentTemperature">Perceived ("feels like") temperature, °C.</param>
/// <param name="PrecipitationProbability">Probability of precipitation in the current hour, %; null when unknown.</param>
/// <param name="WindSpeed">Wind speed at 10 m, km/h.</param>
/// <param name="WeatherCode">WMO weather code.</param>
/// <param name="Description">Russian description of the weather code.</param>
/// <param name="Kind">Icon key: clear, partly-cloudy, cloudy, fog, drizzle, rain, snow, thunderstorm or unknown.</param>
/// <param name="IsDay">Whether it is daytime in the city.</param>
public record CurrentWeatherDto(
    string Time,
    double Temperature,
    double ApparentTemperature,
    int? PrecipitationProbability,
    double WindSpeed,
    int WeatherCode,
    string Description,
    string Kind,
    bool IsDay
);

/// <param name="Time">Local time of the hour in the city ("2026-12-09T18:00").</param>
/// <param name="IsDay">Whether the hour is in daylight; null when the provider did not say.</param>
public record HourlyWeatherDto(
    string Time,
    double Temperature,
    int? PrecipitationProbability,
    double WindSpeed,
    int WeatherCode,
    string Description,
    string Kind,
    bool? IsDay = null
);

/// <param name="Name">Provider name.</param>
/// <param name="Url">Provider web site; the CC BY 4.0 licence requires a link next to the data.</param>
/// <param name="License">Licence of the data.</param>
/// <param name="LicenseUrl">Licence text.</param>
public record WeatherSourceDto(string Name, string Url, string License, string LicenseUrl);
