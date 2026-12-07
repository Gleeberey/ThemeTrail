using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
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

    public PlaceService(ThemeTrailDbContext context)
    {
        _context = context;
    }

    private static IQueryable<PlaceDto> ProjectPlaces(
        IQueryable<Place> query)
    {
        return query.Select(place => new PlaceDto(
            place.Id,
            place.CityId,
            place.City.Name,
            place.Name,
            place.Description,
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
                    place.ImageSourceUrl)));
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