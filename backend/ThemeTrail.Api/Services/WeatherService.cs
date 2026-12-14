using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Weather;

namespace ThemeTrail.Api.Services;

public enum WeatherLookupStatus
{
    Found,
    CityNotFound,
    CityWithoutCoordinates,
}

public sealed record WeatherLookup(WeatherLookupStatus Status, WeatherDto? Weather = null);

public interface IWeatherService
{
    /// <exception cref="WeatherUnavailableException">The provider failed and nothing usable is cached.</exception>
    Task<WeatherLookup> GetWeatherAsync(int cityId, CancellationToken cancellationToken);
}

/// <summary>
/// Weather of a catalog city: coordinates come from the database, the forecast from the provider, and the
/// result is cached in Redis for <see cref="WeatherOptions.CacheTtl"/> so that all visitors of a city share one
/// provider request. Without Redis every request reaches the provider.
/// </summary>
public sealed class WeatherService(
    ThemeTrailDbContext context,
    IWeatherProvider provider,
    ICatalogCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider time,
    ILogger<WeatherService> logger) : IWeatherService
{
    public static readonly WeatherSourceDto Source = new(
        "Open-Meteo", "https://open-meteo.com/", "CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/");

    public async Task<WeatherLookup> GetWeatherAsync(int cityId, CancellationToken cancellationToken)
    {
        var city = await context.Cities
            .AsNoTracking()
            .Where(c => c.Id == cityId)
            .Select(c => new { c.Latitude, c.Longitude })
            .FirstOrDefaultAsync(cancellationToken);

        if (city is null) return new WeatherLookup(WeatherLookupStatus.CityNotFound);
        if (city.Latitude is not { } latitude || city.Longitude is not { } longitude)
            return new WeatherLookup(WeatherLookupStatus.CityWithoutCoordinates);

        var settings = options.Value;
        var weather = await cache.GetOrCreateAsync(
            CacheScopes.Weather,
            $"forecast:{cityId}",
            async ct =>
            {
                var forecast = await provider.GetForecastAsync(latitude, longitude, settings.ForecastHours, ct);
                logger.LogInformation(
                    "Weather for city {CityId} received from {Provider} ({Hours} hourly entries)",
                    cityId, OpenMeteoClient.ProviderName, forecast.Hourly.Count);
                return Map(cityId, forecast, time.GetUtcNow());
            },
            cancellationToken,
            settings.CacheTtl);

        return new WeatherLookup(WeatherLookupStatus.Found, weather);
    }

    public static WeatherDto Map(int cityId, ProviderForecast forecast, DateTimeOffset fetchedAtUtc)
    {
        var c = forecast.Current;
        var current = new CurrentWeatherDto(
            c.Time, c.Temperature, c.ApparentTemperature, c.PrecipitationProbability, c.WindSpeed,
            c.WeatherCode, WeatherCodes.Describe(c.WeatherCode), WeatherCodes.Kind(c.WeatherCode), c.IsDay);

        var hourly = forecast.Hourly
            .Select(h => new HourlyWeatherDto(
                h.Time, h.Temperature, h.PrecipitationProbability, h.WindSpeed, h.WeatherCode,
                WeatherCodes.Describe(h.WeatherCode), WeatherCodes.Kind(h.WeatherCode), h.IsDay))
            .ToList();

        var adviceCode = WalkingAdvice.CodeFor(c, forecast.Hourly);
        return new WeatherDto(
            cityId, forecast.Timezone, forecast.UtcOffsetSeconds, current, hourly,
            WalkingAdvice.Text(adviceCode), fetchedAtUtc, Source, adviceCode);
    }
}
