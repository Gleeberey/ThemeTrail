using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.Exceptions;
using ThemeTrail.Api.Services;

var builder = WebApplication.CreateBuilder(args);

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
    };
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure global exception handling.
app.UseExceptionHandler();

// Generate Problem Details for empty HTTP error responses.
app.UseStatusCodePages();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();