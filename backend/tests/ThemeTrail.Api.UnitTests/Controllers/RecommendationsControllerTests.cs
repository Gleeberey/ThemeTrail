using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ThemeTrail.Api.Controllers;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Controllers;

public class RecommendationsControllerTests
{
    [Fact]
    public async Task Recommend_ReturnsOkWithServiceResult_AndPassesToken()
    {
        var service = Substitute.For<IRecommendationService>();
        var request = new RecommendationRequestDto { CityId = 1, PreferredThemeIds = [1], Limit = 3 };
        IReadOnlyList<RecommendedRouteDto> recommendations = [new(1, TestData.Route(1, 1))];
        using var cts = new CancellationTokenSource();
        service.RecommendAsync(request, cts.Token).Returns(recommendations);
        var controller = new RecommendationsController(service).WithContext();

        var result = await controller.Recommend(request, cts.Token);

        Assert.Same(recommendations, Assert.IsType<OkObjectResult>(result.Result).Value);
        await service.Received(1).RecommendAsync(request, cts.Token);
    }
}
