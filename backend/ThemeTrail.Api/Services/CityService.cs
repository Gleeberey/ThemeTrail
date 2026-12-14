using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;

namespace ThemeTrail.Api.Services;

public interface ICityService
{
    Task<IReadOnlyList<CityDto>> GetCitiesAsync(
        CancellationToken cancellationToken);
}

public class CityService : ICityService
{
    private readonly ThemeTrailDbContext _context;
    private readonly string _language;

    public CityService(ThemeTrailDbContext context, IContentLanguage? language = null)
    {
        _context = context;
        _language = (language ?? FixedContentLanguage.Base).Code;
    }

    public async Task<IReadOnlyList<CityDto>> GetCitiesAsync(
        CancellationToken cancellationToken)
    {
        var language = _language;
        return await _context.Cities
            .AsNoTracking()
            .OrderBy(city => city.Name)
            .Select(city => new CityDto(
                city.Id,
                city.Name,
                city.CountryCode,
                city.NameRu,
                city.Translations.Where(t => t.Locale == language).Select(t => t.Description).FirstOrDefault()
                    ?? city.Description,
                city.Latitude,
                city.Longitude,
                city.ImageUrl,
                city.ImageUrl == null || city.ImageLicense == null || city.ImageSourceUrl == null
                    ? null
                    : new ImageAttributionDto(
                        city.ImageAuthor,
                        city.ImageLicense,
                        city.ImageLicenseUrl,
                        city.ImageSourceUrl),
                city.Translations.Where(t => t.Locale == language).Select(t => t.Name).FirstOrDefault()
                    ?? (language == ContentLanguages.Base ? city.NameRu ?? city.Name : city.Name),
                city.Translations.Any(t => t.Locale == language && t.Description != null)
                    ? language
                    : ContentLanguages.Base))
            .ToListAsync(cancellationToken);
    }
}