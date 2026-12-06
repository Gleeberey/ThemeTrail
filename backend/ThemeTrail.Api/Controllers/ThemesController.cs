using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/themes")]
public class ThemesController : ControllerBase
{
    private readonly IThemeService _themeService;

    public ThemesController(IThemeService themeService)
    {
        _themeService = themeService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyList<ThemeDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ThemeDto>>> GetThemes(
        CancellationToken cancellationToken)
    {
        var themes = await _themeService.GetThemesAsync(
            cancellationToken);

        return Ok(themes);
    }

    [HttpGet("{slug}")]
    [ProducesResponseType(
        typeof(ThemeDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ThemeDto>> GetThemeBySlug(
        [FromRoute]
        [StringLength(100, MinimumLength = 1)]
        string slug,
        CancellationToken cancellationToken)
    {
        var theme = await _themeService.GetThemeBySlugAsync(
            slug,
            cancellationToken);

        if (theme is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Theme not found");
        }

        return Ok(theme);
    }
}