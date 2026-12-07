using NSubstitute;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Services;

public class RecommendationServiceTests
{
    [Fact]
    public void RankRoutes_OrdersByPreferenceThenId()
    {
        var routes = new[]
        {
            TestData.Route(10, themeId: 2),
            TestData.Route(3, themeId: 1),
            TestData.Route(7, themeId: 2),
            TestData.Route(5, themeId: 1),
        };

        var result = RecommendationService.RankRoutes(routes, [2, 1], 10);

        Assert.Equal([7, 10, 3, 5], result.Select(r => r.Route.Id));
        Assert.Equal([1, 1, 2, 2], result.Select(r => r.PreferenceRank));
    }

    [Fact]
    public void RankRoutes_ExcludesNonPreferredThemes()
    {
        var routes = new[] { TestData.Route(1, 1), TestData.Route(2, 9) };

        var result = RecommendationService.RankRoutes(routes, [1], 10);

        var item = Assert.Single(result);
        Assert.Equal(1, item.Route.Id);
    }

    [Fact]
    public void RankRoutes_AppliesLimit()
    {
        var routes = Enumerable.Range(1, 6).Select(i => TestData.Route(i, 1)).ToList();

        var result = RecommendationService.RankRoutes(routes, [1], 3);

        Assert.Equal([1, 2, 3], result.Select(r => r.Route.Id));
    }

    [Fact]
    public void RankRoutes_LimitLargerThanCount_ReturnsAll()
    {
        var routes = new[] { TestData.Route(1, 1), TestData.Route(2, 1) };

        var result = RecommendationService.RankRoutes(routes, [1], 20);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void RankRoutes_PreferenceRankIsIndexPlusOne_EvenWhenEarlierThemesAbsent()
    {
        var routes = new[] { TestData.Route(1, themeId: 2) };

        var result = RecommendationService.RankRoutes(routes, [99999, 2], 5);

        Assert.Equal(2, Assert.Single(result).PreferenceRank);
    }

    [Fact]
    public void RankRoutes_NoRoutes_ReturnsEmpty()
    {
        var result = RecommendationService.RankRoutes([], [1, 2], 5);

        Assert.Empty(result);
    }

    [Fact]
    public void RankRoutes_NoMatchingThemes_ReturnsEmpty()
    {
        var result = RecommendationService.RankRoutes([TestData.Route(1, 5)], [1, 2], 5);

        Assert.Empty(result);
    }

    [Fact]
    public async Task RecommendAsync_QueriesRoutesByCityAndPassesCancellationToken()
    {
        var routeService = Substitute.For<IRouteService>();
        routeService
            .GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>())
            .Returns([TestData.Route(1, 4, cityId: 7)]);
        var service = new RecommendationService(routeService);
        using var cts = new CancellationTokenSource();
        var request = new RecommendationRequestDto
        {
            CityId = 7,
            PreferredThemeIds = [4],
            Limit = 5
        };

        var result = await service.RecommendAsync(request, cts.Token);

        await routeService.Received(1).GetRoutesAsync(
            Arg.Is<RouteQueryParameters>(p => p.CityId == 7 && p.ThemeId == null && p.Search == null),
            cts.Token);
        var item = Assert.Single(result);
        Assert.Equal(1, item.PreferenceRank);
    }
}
