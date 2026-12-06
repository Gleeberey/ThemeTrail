using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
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

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();