using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.UnitTests.Controllers;

public class ThemesControllerTests
{
    private readonly IThemeService _service = Substitute.For<IThemeService>();
    private readonly ThemesController _controller;

    public ThemesControllerTests()
    {
        _controller = new ThemesController(_service).WithContext();
    }

    [Fact]
    public async Task GetThemes_ReturnsOkWithServiceResult()
    {
        IReadOnlyList<ThemeDto> themes = [new ThemeDto(1, "art", "Art", null, null)];
        using var cts = new CancellationTokenSource();
        _service.GetThemesAsync(cts.Token).Returns(themes);

        var result = await _controller.GetThemes(cts.Token);

        Assert.Same(themes, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetThemesAsync(cts.Token);
    }

    [Fact]
    public async Task GetThemeBySlug_Found_ReturnsOk()
    {
        var theme = new ThemeDto(1, "art", "Art", "d", "i");
        using var cts = new CancellationTokenSource();
        _service.GetThemeBySlugAsync("art", cts.Token).Returns(theme);

        var result = await _controller.GetThemeBySlug("art", cts.Token);

        Assert.Same(theme, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetThemeBySlugAsync("art", cts.Token);
    }

    [Fact]
    public async Task GetThemeBySlug_Missing_ReturnsProblem404()
    {
        _service.GetThemeBySlugAsync("nope", Arg.Any<CancellationToken>()).Returns((ThemeDto?)null);

        var result = await _controller.GetThemeBySlug("nope", CancellationToken.None);

        var problem = ControllerTestHelper.AssertNotFound(result.Result);
        Assert.Equal("Theme not found", problem.Detail);
    }
}
