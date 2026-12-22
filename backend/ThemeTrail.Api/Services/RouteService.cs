using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RouteEntity = ThemeTrail.Api.Models.Route;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;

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
    private readonly string _language;

    public RouteService(ThemeTrailDbContext context, IContentLanguage? language = null)
    {
        _context = context;
        _language = (language ?? FixedContentLanguage.Base).Code;
    }

    private IQueryable<RouteDto> ProjectRoutes(
        IQueryable<RouteEntity> query)
    {
        var language = _language;
        return query.Select(route => new RouteDto(
            route.Id,
            route.CityId,
            route.City.Name,
            route.ThemeId,
            route.Theme.Slug,
            route.Slug,
            route.Translations.Where(t => t.Locale == language).Select(t => t.Title).FirstOrDefault() ?? route.Title,
            route.Translations.Any(t => t.Locale == language)
                ? route.Translations.Where(t => t.Locale == language).Select(t => t.Subtitle).FirstOrDefault()
                : route.Subtitle,
            route.Translations.Where(t => t.Locale == language).Select(t => t.Description).FirstOrDefault()
                ?? route.Description,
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
                    routePlace.Place.Translations.Where(t => t.Locale == language).Select(t => t.Name).FirstOrDefault()
                        ?? (language == ContentLanguages.Base
                            ? null
                            : routePlace.Place.Translations
                                .Where(t => t.Locale == ContentLanguages.NameFallback).Select(t => t.Name).FirstOrDefault())
                        ?? routePlace.Place.Name,
                    routePlace.Place.Translations.Where(t => t.Locale == language).Select(t => t.Description).FirstOrDefault()
                        ?? routePlace.Place.Description,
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
                            routePlace.Place.ImageSourceUrl),
                    routePlace.Place.Translations.Any(t => t.Locale == language && t.Description != null)
                        ? language
                        : ContentLanguages.Base,
                    routePlace.Place.DataCheckedAt))
                .ToList(),
            null,
            route.Translations.Any(t => t.Locale == language) ? language : ContentLanguages.Base));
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

            var language = _language;
            query = query.Where(route =>
                route.Translations.Any(t => t.Locale == language &&
                    (EF.Functions.ILike(t.Title, pattern, "!") ||
                     EF.Functions.ILike(t.Description, pattern, "!") ||
                     (t.Subtitle != null && EF.Functions.ILike(t.Subtitle, pattern, "!")))) ||
                route.RoutePlaces.Any(routePlace => routePlace.Place.Translations.Any(t =>
                    t.Locale == language && t.Name != null && EF.Functions.ILike(t.Name, pattern, "!"))) ||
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

        // Apply sorting by the title shown in the requested language.
        var sortLanguage = _language;
        query = parameters.Sort switch
        {
            "title" => query
                .OrderBy(route => route.Translations.Where(t => t.Locale == sortLanguage).Select(t => t.Title).FirstOrDefault() ?? route.Title)
                .ThenBy(route => route.Id),

            "title-desc" => query
                .OrderByDescending(route => route.Translations.Where(t => t.Locale == sortLanguage).Select(t => t.Title).FirstOrDefault() ?? route.Title)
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