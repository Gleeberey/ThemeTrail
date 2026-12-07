using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using RouteEntity = ThemeTrail.Api.Models.Route;

namespace ThemeTrail.Api.Services;

public interface IRouteService
{
    Task<IReadOnlyList<RouteDto>> GetRoutesAsync(
        RouteQueryParameters parameters,
        CancellationToken cancellationToken);

    Task<RouteDto?> GetRouteByIdAsync(
        int id,
        CancellationToken cancellationToken);
}

public class RouteService : IRouteService
{
    private readonly ThemeTrailDbContext _context;

    public RouteService(ThemeTrailDbContext context)
    {
        _context = context;
    }

    private static IQueryable<RouteDto> ProjectRoutes(
        IQueryable<RouteEntity> query)
    {
        return query.Select(route => new RouteDto(
            route.Id,
            route.CityId,
            route.City.Name,
            route.ThemeId,
            route.Theme.Slug,
            route.Slug,
            route.Title,
            route.Subtitle,
            route.Description,
            route.Theme.Icon,
            route.ImageUrl,
            route.DurationMinutes,
            route.DistanceMeters,
            route.ImageLicense == null || route.ImageSourceUrl == null
                ? null
                : new ImageAttributionDto(
                    route.ImageAuthor,
                    route.ImageLicense,
                    route.ImageLicenseUrl,
                    route.ImageSourceUrl),
            route.RoutePlaces
                .OrderBy(routePlace => routePlace.VisitOrder)
                .Select(routePlace => new RoutePlaceDto(
                    routePlace.Place.Id,
                    routePlace.Place.Name,
                    routePlace.Place.Description,
                    routePlace.Place.Address,
                    routePlace.Place.ImageUrl,
                    routePlace.Place.ImageAlt,
                    routePlace.Place.Latitude,
                    routePlace.Place.Longitude,
                    routePlace.VisitOrder,
                    routePlace.Place.SourceUrl,
                    routePlace.Place.WikidataId,
                    routePlace.Place.ImageLicense == null || routePlace.Place.ImageSourceUrl == null
                        ? null
                        : new ImageAttributionDto(
                            routePlace.Place.ImageAuthor,
                            routePlace.Place.ImageLicense,
                            routePlace.Place.ImageLicenseUrl,
                            routePlace.Place.ImageSourceUrl)))
                .ToList()));
    }

    public async Task<IReadOnlyList<RouteDto>> GetRoutesAsync(
        RouteQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var query = _context.Routes.AsNoTracking();

        // Filter by city.
        if (parameters.CityId.HasValue)
        {
            query = query.Where(route =>
                route.CityId == parameters.CityId.Value);
        }

        // Filter by theme.
        if (parameters.ThemeId.HasValue)
        {
            query = query.Where(route =>
                route.ThemeId == parameters.ThemeId.Value);
        }

        // Search routes and their places.
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var search = parameters.Search.Trim()
                .Replace("!", "!!")
                .Replace("%", "!%")
                .Replace("_", "!_");

            var pattern = $"%{search}%";

            query = query.Where(route =>
                EF.Functions.ILike(
                    route.Title, pattern, "!") ||
                EF.Functions.ILike(
                    route.Description, pattern, "!") ||
                (route.Subtitle != null &&
                    EF.Functions.ILike(
                        route.Subtitle, pattern, "!")) ||
                route.RoutePlaces.Any(routePlace =>
                    EF.Functions.ILike(
                        routePlace.Place.Name, pattern, "!")));
        }

        // Apply sorting.
        query = parameters.Sort switch
        {
            "title" => query
                .OrderBy(route => route.Title)
                .ThenBy(route => route.Id),

            "title-desc" => query
                .OrderByDescending(route => route.Title)
                .ThenBy(route => route.Id),

            _ => query.OrderBy(route => route.Id)
        };

        return await ProjectRoutes(query)
            .ToListAsync(cancellationToken);
    }

    public async Task<RouteDto?> GetRouteByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var query = _context.Routes
            .AsNoTracking()
            .Where(route => route.Id == id);

        var route = await ProjectRoutes(query)
            .SingleOrDefaultAsync(cancellationToken);
        if (route is null) return null;

        // The path is large: it is loaded for the detail view only, never for the list.
        var stored = await query
            .Select(r => new { r.WalkingPath, r.WalkingPathSource, r.WalkingPathAttribution })
            .SingleAsync(cancellationToken);

        return route with
        {
            Path = ToPathDto(
                stored.WalkingPath,
                stored.WalkingPathSource,
                stored.WalkingPathAttribution,
                route.DistanceMeters,
                route.DurationMinutes)
        };
    }

    /// <summary>Maps the stored jsonb polyline to the API contract; null when the route has no path.</summary>
    public static RoutePathDto? ToPathDto(
        string? walkingPath,
        string? source,
        string? attribution,
        int? distanceMeters,
        int? durationMinutes)
    {
        if (string.IsNullOrWhiteSpace(walkingPath) || source is null || attribution is null)
        {
            return null;
        }

        var coordinates = JsonSerializer.Deserialize<double[][]>(walkingPath);
        if (coordinates is null || coordinates.Length < 2)
        {
            return null;
        }

        return new RoutePathDto(
            coordinates,
            distanceMeters ?? 0,
            durationMinutes ?? 0,
            source,
            attribution);
    }
}