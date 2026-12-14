using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Models;

namespace ThemeTrail.Api.Services;

public interface IThemeService
{
    Task<IReadOnlyList<ThemeDto>> GetThemesAsync(
        CancellationToken cancellationToken);

    Task<ThemeDto?> GetThemeBySlugAsync(
        string slug,
        CancellationToken cancellationToken);
}

public class ThemeService : IThemeService
{
    private readonly ThemeTrailDbContext _context;
    private readonly string _language;

    public ThemeService(ThemeTrailDbContext context, IContentLanguage? language = null)
    {
        _context = context;
        _language = (language ?? FixedContentLanguage.Base).Code;
    }

    private IQueryable<ThemeDto> ProjectThemes(
        IQueryable<Theme> query)
    {
        var language = _language;
        return query.Select(theme => new ThemeDto(
            theme.Id,
            theme.Slug,
            theme.Translations.Where(t => t.Locale == language).Select(t => t.Name).FirstOrDefault() ?? theme.Name,
            theme.Translations.Any(t => t.Locale == language)
                ? theme.Translations.Where(t => t.Locale == language).Select(t => t.Description).FirstOrDefault()
                : theme.Description,
            theme.Icon,
            theme.Translations.Any(t => t.Locale == language) ? language : ContentLanguages.Base));
    }

    public async Task<IReadOnlyList<ThemeDto>> GetThemesAsync(
        CancellationToken cancellationToken)
    {
        var query = _context.Themes
            .AsNoTracking()
            .OrderBy(theme => theme.Id);

        return await ProjectThemes(query)
            .ToListAsync(cancellationToken);
    }

    public async Task<ThemeDto?> GetThemeBySlugAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        var query = _context.Themes
            .AsNoTracking()
            .Where(theme => theme.Slug == slug);

        return await ProjectThemes(query)
            .SingleOrDefaultAsync(cancellationToken);
    }
}