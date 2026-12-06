using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Models;

namespace ThemeTrail.Api.Services;

public interface IPlaceService
{
    Task<IReadOnlyList<PlaceDto>> GetPlacesAsync(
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
            place.SourceUrl));
    }

    public async Task<IReadOnlyList<PlaceDto>> GetPlacesAsync(
        CancellationToken cancellationToken)
    {
        var query = _context.Places
            .AsNoTracking()
            .OrderBy(place => place.Id);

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