using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;

namespace ThemeTrail.Api.Services;

public interface ICityService
{
    Task<IReadOnlyList<CityDto>> GetCitiesAsync(
        CancellationToken cancellationToken);
}

public class CityService : ICityService
{
    private readonly ThemeTrailDbContext _context;

    public CityService(ThemeTrailDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<CityDto>> GetCitiesAsync(
        CancellationToken cancellationToken)
    {
        return await _context.Cities
            .AsNoTracking()
            .OrderBy(city => city.Name)
            .Select(city => new CityDto(
                city.Id,
                city.Name,
                city.CountryCode,
                city.NameRu,
                city.Description,
                city.Latitude,
                city.Longitude,
                city.ImageUrl,
                city.ImageUrl == null || city.ImageLicense == null || city.ImageSourceUrl == null
                    ? null
                    : new ImageAttributionDto(
                        city.ImageAuthor,
                        city.ImageLicense,
                        city.ImageLicenseUrl,
                        city.ImageSourceUrl)))
            .ToListAsync(cancellationToken);
    }
}