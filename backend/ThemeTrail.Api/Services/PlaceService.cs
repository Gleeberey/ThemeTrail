using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Models;

namespace ThemeTrail.Api.Services;

public interface IPlaceService
{
    Task<IReadOnlyList<PlaceDto>> GetPlacesAsync(
        int? cityId,
        CancellationToken cancellationToken);

    Task<PlaceDto?> GetPlaceByIdAsync(
        int id,
        CancellationToken cancellationToken);
}

public class PlaceService : IPlaceService
{
    private readonly ThemeTrailDbContext _context;
    private readonly string _language;

    public PlaceService(ThemeTrailDbContext context, IContentLanguage? language = null)
    {
        _context = context;
        _language = (language ?? FixedContentLanguage.Base).Code;
    }

    private IQueryable<PlaceDto> ProjectPlaces(
        IQueryable<Place> query)
    {
        var language = _language;
        return query.Select(place => new PlaceDto(
            place.Id,
            place.CityId,
            place.City.Name,
            // A place without a name in the requested language is shown with its English name (Latin script
            // reads better than Cyrillic for most visitors), and only then with the Russian one.
            place.Translations.Where(t => t.Locale == language).Select(t => t.Name).FirstOrDefault()
                ?? (language == ContentLanguages.Base
                    ? null
                    : place.Translations.Where(t => t.Locale == ContentLanguages.NameFallback).Select(t => t.Name).FirstOrDefault())
                ?? place.Name,
            place.Translations.Where(t => t.Locale == language).Select(t => t.Description).FirstOrDefault()
                ?? place.Description,
            place.Address,
            place.Latitude,
            place.Longitude,
            place.ImageUrl,
            place.ImageAlt,
            place.SourceUrl,
            place.WikidataId,
            place.ImageLicense == null || place.ImageSourceUrl == null
                ? null
                : new ImageAttributionDto(
                    place.ImageAuthor,
                    place.ImageLicense,
                    place.ImageLicenseUrl,
                    place.ImageSourceUrl),
            place.Translations.Any(t => t.Locale == language && t.Description != null)
                ? language
                : ContentLanguages.Base,
            place.DataCheckedAt));
    }

    public async Task<IReadOnlyList<PlaceDto>> GetPlacesAsync(
        int? cityId,
        CancellationToken cancellationToken)
    {
        var places = _context.Places.AsNoTracking();

        // Filter by city.
        if (cityId.HasValue)
        {
            places = places.Where(place => place.CityId == cityId.Value);
        }

        var query = places.OrderBy(place => place.Id);

        return await ProjectPlaces(query)
            .ToListAsync(cancellationToken);
    }

    public async Task<PlaceDto?> GetPlaceByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var query = _context.Places
            .AsNoTracking()
            .Where(place => place.Id == id);

        return await ProjectPlaces(query)
            .SingleOrDefaultAsync(cancellationToken);
    }
}