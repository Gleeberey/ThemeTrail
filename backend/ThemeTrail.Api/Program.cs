using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.Exceptions;
using ThemeTrail.Api.HealthChecks;
using ThemeTrail.Api.Middleware;
using ThemeTrail.Api.Services;

var builder = WebApplication.CreateBuilder(args);

const string CorsPolicyName = "FrontendPolicy";
const string ReadinessTag = "ready";

// Configure the database connection.
var connectionString = builder.Configuration
    .GetConnectionString("ThemeTrailDatabase")
    ?? throw new InvalidOperationException(
        "Connection string 'ThemeTrailDatabase' was not found.");

// Register the database context.
builder.Services.AddDbContext<ThemeTrailDbContext>(options =>
    options.UseNpgsql(connectionString));

// Register application services.
builder.Services.AddScoped<ICityService, CityService>();
builder.Services.AddScoped<IThemeService, ThemeService>();
builder.Services.AddScoped<IRouteService, RouteService>();
builder.Services.AddScoped<IPlaceService, PlaceService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();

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
builder.Services.AddOpenApi();

var app = builder.Build();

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

app.UseHttpsRedirection();

// Apply the frontend CORS policy.
app.UseCors(CorsPolicyName);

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