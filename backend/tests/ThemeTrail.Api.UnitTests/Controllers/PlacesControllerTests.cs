using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.UnitTests.Controllers;

public class PlacesControllerTests
{
    private readonly IPlaceService _service = Substitute.For<IPlaceService>();
    private readonly PlacesController _controller;

    public PlacesControllerTests()
    {
        _controller = new PlacesController(_service).WithContext();
    }

    private static PlaceDto Place(int id) =>
        new(id, 1, "City", "Name", "Desc", "Addr", null, null, null, null, null);

    [Fact]
    public async Task GetPlaces_ReturnsOkWithServiceResult()
    {
        IReadOnlyList<PlaceDto> places = [Place(1)];
        using var cts = new CancellationTokenSource();
        _service.GetPlacesAsync(cts.Token).Returns(places);

        var result = await _controller.GetPlaces(cts.Token);

        Assert.Same(places, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetPlacesAsync(cts.Token);
    }

    [Fact]
    public async Task GetPlaceById_Found_ReturnsOk()
    {
        var place = Place(5);
        using var cts = new CancellationTokenSource();
        _service.GetPlaceByIdAsync(5, cts.Token).Returns(place);

        var result = await _controller.GetPlaceById(5, cts.Token);

        Assert.Same(place, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).GetPlaceByIdAsync(5, cts.Token);
    }

    [Fact]
    public async Task GetPlaceById_Missing_ReturnsProblem404()
    {
        _service.GetPlaceByIdAsync(404, Arg.Any<CancellationToken>()).Returns((PlaceDto?)null);

        var result = await _controller.GetPlaceById(404, CancellationToken.None);

        var problem = ControllerTestHelper.AssertNotFound(result.Result);
        Assert.Equal("Place not found", problem.Detail);
    }
}
