using Npgsql;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.Routing;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ThemeTrail.Api.Observability;

/// <summary>
/// OpenTelemetry setup: traces (ASP.NET Core, HttpClient, Npgsql), metrics (ASP.NET Core,
/// HttpClient, .NET runtime) and logs, all exported over OTLP to the collector.
/// Telemetry is enabled only when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is configured,
/// so local development and tests run without a collector.
/// </summary>
public static class TelemetryExtensions
{
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    public const string ServiceNameKey = "OTEL_SERVICE_NAME";
    public const string DefaultServiceName = "themetrail-api";

    public static bool IsEnabled(IConfiguration configuration)
        => !string.IsNullOrWhiteSpace(configuration[OtlpEndpointKey]);

    public static WebApplicationBuilder AddThemeTrailTelemetry(this WebApplicationBuilder builder)
    {
        if (!IsEnabled(builder.Configuration))
        {
            return builder;
        }

        var serviceName = builder.Configuration[ServiceNameKey] ?? DefaultServiceName;

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                    // Health probes run every few seconds and would drown real traffic.
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation(options =>
                    options.EnrichWithHttpRequestMessage = RedactPlanningUrl)
                .AddSource(MessagingTelemetry.SourceName)
                .AddNpgsql())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter(CacheMetrics.MeterName)
                .AddRuntimeInstrumentation())
            .WithLogging(_ => { }, options =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = true;
            })
            .UseOtlpExporter();

        return builder;
    }

    /// <summary>
    /// The route planner's requests contain the user's start point in the URL path: keep only scheme, host and
    /// the service name in the span.
    /// </summary>
    public static void RedactPlanningUrl(System.Diagnostics.Activity activity, HttpRequestMessage request)
    {
        if (!request.Options.TryGetValue(OsrmPlanningClient.RedactUrl, out var redact) || !redact) return;
        var uri = request.RequestUri;
        var safe = uri is null ? "redacted" : $"{uri.Scheme}://{uri.Authority}/{OsrmPlanningClient.TablePath.Split('/')[0]}/[redacted]";
        activity.SetTag("url.full", safe);
        activity.SetTag("http.url", safe);
        activity.SetTag("url.path", null);
        activity.SetTag("url.query", null);
    }
}
