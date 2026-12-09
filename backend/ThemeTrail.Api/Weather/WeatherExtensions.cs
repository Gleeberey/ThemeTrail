using Microsoft.Extensions.Options;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Weather;

public static class WeatherExtensions
{
    /// <summary>
    /// Registers the weather service and the typed Open-Meteo client. The provider timeout comes from
    /// <c>Weather:TimeoutSeconds</c>; outgoing requests are traced by the OpenTelemetry HttpClient instrumentation.
    /// </summary>
    public static IServiceCollection AddWeather(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WeatherOptions>()
            .Bind(configuration.GetSection(WeatherOptions.SectionName))
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps,
                "Weather:BaseUrl must be an absolute https URL.")
            .Validate(o => o.TimeoutSeconds is >= 1 and <= 30, "Weather:TimeoutSeconds must be between 1 and 30.")
            .Validate(o => o.ForecastHours is >= 1 and <= 48, "Weather:ForecastHours must be between 1 and 48.")
            .Validate(o => o.CacheTtl > TimeSpan.Zero && o.CacheTtl <= TimeSpan.FromHours(6),
                "Weather:CacheTtl must be positive and at most 6 hours.")
            .ValidateOnStart();

        services.AddHttpClient<IWeatherProvider, OpenMeteoClient>((provider, http) =>
        {
            var options = provider.GetRequiredService<IOptions<WeatherOptions>>().Value;
            http.BaseAddress = new Uri(options.BaseUrl.EndsWith('/') ? options.BaseUrl : options.BaseUrl + "/");
            http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ThemeTrail/1.0 (diploma project)");
        });

        services.TryAddTimeProvider();
        services.AddScoped<IWeatherService, WeatherService>();
        return services;
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);
    }
}
