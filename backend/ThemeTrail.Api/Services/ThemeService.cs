using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.DTOs;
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

    public ThemeService(ThemeTrailDbContext context)
    {
        _context = context;
    }

    private static IQueryable<ThemeDto> ProjectThemes(
        IQueryable<Theme> query)
    {
        return query.Select(theme => new ThemeDto(
            theme.Id,
            theme.Slug,
            theme.Name,
            theme.Description,
            theme.Icon));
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