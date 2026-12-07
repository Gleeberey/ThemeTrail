using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Controllers;

public class RoutesControllerTests
{
    private readonly IRouteService _service = Substitute.For<IRouteService>();
    private readonly RoutesController _controller;

    public RoutesControllerTests()
    {
        _controller = new RoutesController(_service).WithContext();
    }

    [Fact]
    public async Task GetRoutes_ReturnsOkAndForwardsParametersAndToken()
    {
        IReadOnlyList<RouteDto> routes = [TestData.Route(1, 1)];
        var parameters = new RouteQueryParameters { CityId = 2, Sort = "title" };
        using var cts = new CancellationTokenSource();
        _service.GetRoutesAsync(parameters, cts.Token).Returns(routes);

        var result = await _controller.GetRoutes(parameters, cts.Token);

        Assert.Same(routes, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetRoutesAsync(parameters, cts.Token);
    }

    [Fact]
    public async Task GetRouteById_Found_ReturnsOk()
    {
        var route = TestData.Route(3, 1);
        using var cts = new CancellationTokenSource();
        _service.GetRouteByIdAsync(3, cts.Token).Returns(route);

        var result = await _controller.GetRouteById(3, cts.Token);

        Assert.Same(route, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetRouteByIdAsync(3, cts.Token);
    }

    [Fact]
    public async Task GetRouteById_Missing_ReturnsProblem404()
    {
        _service.GetRouteByIdAsync(9, Arg.Any<CancellationToken>()).Returns((RouteDto?)null);

        var result = await _controller.GetRouteById(9, CancellationToken.None);

        var problem = ControllerTestHelper.AssertNotFound(result.Result);
        Assert.Equal("Route not found", problem.Detail);
    }
}
