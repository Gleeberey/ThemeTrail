using Microsoft.Extensions.Options;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Routing;

public static class RoutingExtensions
{
    /// <summary>
    /// Registers on-demand routing: the typed FOSSGIS OSRM client (timeout from <c>Routing:TimeoutSeconds</c>),
    /// the process-wide request gate that enforces the provider's one-request-per-second policy, and the
    /// directions service. Outgoing requests are traced by the OpenTelemetry HttpClient instrumentation.
    /// </summary>
    public static IServiceCollection AddTravelRouting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RoutingOptions>()
            .Bind(configuration.GetSection(RoutingOptions.SectionName))
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps,
                "Routing:BaseUrl must be an absolute https URL.")
            .Validate(o => o.TimeoutSeconds is >= 1 and <= 30, "Routing:TimeoutSeconds must be between 1 and 30.")
            .Validate(o => o.MinRequestInterval >= TimeSpan.Zero && o.MinRequestInterval <= TimeSpan.FromSeconds(10),
                "Routing:MinRequestInterval must be between 0 and 10 seconds.")
            .Validate(o => o.CacheTtl > TimeSpan.Zero && o.CacheTtl <= TimeSpan.FromDays(7),
                "Routing:CacheTtl must be positive and at most 7 days.")
            .Validate(o => o.WalkingApproachThresholdMeters is >= 0 and <= 1000,
                "Routing:WalkingApproachThresholdMeters must be between 0 and 1000.")
            .ValidateOnStart();

        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);

        services.AddSingleton<RoutingRequestGate>();
        services.AddHttpClient<IRoutingProvider, OsrmRoutingClient>((provider, http) =>
        {
            var options = provider.GetRequiredService<IOptions<RoutingOptions>>().Value;
            http.BaseAddress = new Uri(options.BaseUrl.EndsWith('/') ? options.BaseUrl : options.BaseUrl + "/");
            http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            // The FOSSGIS usage policy requires a valid User-Agent.
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ThemeTrail/1.0 (diploma project; +https://github.com/Gleeberey/ThemeTrail)");
        });

        services.AddScoped<IPlaceLocationReader, PlaceLocationReader>();
        services.AddScoped<IDirectionsService, DirectionsService>();
        return services;
    }
}
