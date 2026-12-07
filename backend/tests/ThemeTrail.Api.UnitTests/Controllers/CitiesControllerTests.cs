using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.UnitTests.Controllers;

public class CitiesControllerTests
{
    [Fact]
    public async Task GetCities_ReturnsOkWithServiceResult_AndPassesToken()
    {
        var service = Substitute.For<ICityService>();
        IReadOnlyList<CityDto> cities = [new CityDto(1, "Moscow", "RU")];
        using var cts = new CancellationTokenSource();
        service.GetCitiesAsync(cts.Token).Returns(cities);
        var controller = new CitiesController(service).WithContext();

        var result = await controller.GetCities(cts.Token);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(cities, ok.Value);
        await service.Received(1).GetCitiesAsync(cts.Token);
    }
}
