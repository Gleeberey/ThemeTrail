using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using ThemeTrail.DataImporter.Http;
using ThemeTrail.EnrichmentService;
using ThemeTrail.EnrichmentService.Health;
using ThemeTrail.EnrichmentService.Messaging;
using ThemeTrail.EnrichmentService.Processing;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.Configure<EnrichmentOptions>(builder.Configuration.GetSection(EnrichmentOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddSingleton<RabbitMqConnection>();
builder.Services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
builder.Services.AddSingleton<IRouteDefinitionsProvider, FileRouteDefinitionsProvider>();
builder.Services.AddSingleton<IImportStore, PostgresImportStore>();
builder.Services.AddSingleton<CatalogRefreshProcessor>();
builder.Services.AddSingleton<CatalogRefreshHandler>();
builder.Services.AddHostedService<CatalogRefreshConsumer>();

// External sources: descriptive User-Agent (Wikimedia policy), 60 s timeout, the importer's 429/5xx retry handler.
builder.Services.AddHttpClient<ICatalogSource, WikiCatalogSource>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(60);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(WikiCatalogSource.UserAgent);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new RetryHandler(new SocketsHttpHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    }));

builder.Services.AddHealthChecks()
    .AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: ["ready"])
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

// Telemetry is enabled only when an OTLP endpoint is configured (same switch as the API).
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? Telemetry.ServiceName))
        .WithTracing(tracing => tracing
            .AddSource(Telemetry.ActivitySourceName)
            .AddAspNetCoreInstrumentation(options =>
                options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
            .AddHttpClientInstrumentation()
            .AddNpgsql())
        .WithMetrics(metrics => metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation())
        .WithLogging(_ => { }, options =>
        {
            options.IncludeFormattedMessage = true;
            options.IncludeScopes = true;
        })
        .UseOtlpExporter();
}

var app = builder.Build();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.Run();

public partial class Program;
