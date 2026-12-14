using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Weather;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using ThemeTrail.Api.Admin;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.Exceptions;
using ThemeTrail.Api.HealthChecks;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.Middleware;
using ThemeTrail.Api.Observability;
using ThemeTrail.Api.Services;

var builder = WebApplication.CreateBuilder(args);

const string CorsPolicyName = "FrontendPolicy";
const string ReadinessTag = "ready";

// The only JSON body (recommendation request) is tiny; 16 KB is a generous cap.
const long MaxRequestBodyBytes = 16 * 1024;

// Configure the database connection.
var connectionString = builder.Configuration
    .GetConnectionString("ThemeTrailDatabase")
    ?? throw new InvalidOperationException(
        "Connection string 'ThemeTrailDatabase' was not found.");

// Register the database context.
builder.Services.AddDbContext<ThemeTrailDbContext>(options =>
    options.UseNpgsql(connectionString));

// Traces, metrics and logs over OTLP (only when OTEL_EXPORTER_OTLP_ENDPOINT is set).
builder.AddThemeTrailTelemetry();

// Register application services.
// Catalog read services are wrapped by a Redis read-through cache when Redis:ConnectionString is set.
// The content language comes from the ?lang= query parameter (Russian by default).
builder.Services.AddContentLanguage();
builder.Services.AddCatalogServices(builder.Configuration);
builder.Services.AddScoped<IRecommendationService, RecommendationService>();

// Weather of the selected city (Open-Meteo, cached in Redis when it is configured).
builder.Services.AddWeather(builder.Configuration);

// Directions for walking, cycling and driving (FOSSGIS OSRM, throttled, cached in Redis when it is configured).
builder.Services.AddTravelRouting(builder.Configuration);

// RabbitMQ publisher/consumer (only when RabbitMq:Host is set) and the protected admin endpoint.
builder.Services.AddCatalogMessaging(builder.Configuration);
builder.Services.AddAdminEndpoints(builder.Configuration);

// Register health checks.
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>(
        "postgresql",
        tags: new[] { ReadinessTag },
        timeout: TimeSpan.FromSeconds(5));

// Configure allowed frontend origins.
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .WithMethods("GET", "POST")
            .WithHeaders(
                "Content-Type",
                CorrelationIdMiddleware.HeaderName)
            .WithExposedHeaders(
                CorrelationIdMiddleware.HeaderName);
    });
});

// Register global exception handling.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Configure a consistent API error response format.
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        var problem = context.ProblemDetails;

        problem.Extensions.TryAdd(
            "message",
            problem.Detail
                ?? problem.Title
                ?? "The request could not be processed.");

        var correlationId =
            CorrelationIdMiddleware.GetCorrelationId(
                context.HttpContext);

        if (correlationId is not null)
        {
            problem.Extensions.TryAdd(
                "correlationId",
                correlationId);
        }
    };
});

builder.Services.AddControllers();
builder.Services.AddOpenApi(options => options.AddAdminSecurity());

// Harden the Kestrel server: hide the Server header and limit request bodies.
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
});

var app = builder.Build();

// Add basic security headers to every response, including errors.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["X-Frame-Options"] = "DENY";
        return Task.CompletedTask;
    });

    await next(context);
});

// Resolve and propagate the correlation identifier.
app.UseMiddleware<CorrelationIdMiddleware>();

// Log HTTP requests and their final responses.
app.UseMiddleware<RequestLoggingMiddleware>();

// Configure global exception handling.
app.UseExceptionHandler();

// Generate Problem Details for empty HTTP error responses.
app.UseStatusCodePages();

// Enable interactive API documentation in development only.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Tell browsers to use HTTPS only (not in Development, to avoid caching HSTS for localhost).
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Apply the frontend CORS policy.
app.UseCors(CorsPolicyName);

app.UseRateLimiter();

app.UseAuthorization();

// Map liveness endpoint.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString()
        })
});

// Map readiness endpoint.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(ReadinessTag),
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString()
        })
});

app.MapControllers();

app.Run();
// Exposes the implicit Program class to WebApplicationFactory in integration tests.
public partial class Program;
