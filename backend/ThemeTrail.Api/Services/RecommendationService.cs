using ThemeTrail.Api.DTOs;

namespace ThemeTrail.Api.Services;

public interface IRecommendationService
{
    Task<IReadOnlyList<RecommendedRouteDto>> RecommendAsync(
        RecommendationRequestDto request,
        CancellationToken cancellationToken);
}

public class RecommendationService : IRecommendationService
{
    private readonly IRouteService _routeService;

    public RecommendationService(IRouteService routeService)
    {
        _routeService = routeService;
    }

    public async Task<IReadOnlyList<RecommendedRouteDto>> RecommendAsync(
        RecommendationRequestDto request,
        CancellationToken cancellationToken)
    {
        var parameters = new RouteQueryParameters
        {
            CityId = request.CityId
        };

        var routes = await _routeService.GetRoutesAsync(
            parameters,
            cancellationToken);

        return RankRoutes(
            routes,
            request.PreferredThemeIds,
            request.Limit);
    }

    public static IReadOnlyList<RecommendedRouteDto> RankRoutes(
        IEnumerable<RouteDto> routes,
        int[] preferredThemeIds,
        int limit)
    {
        return routes
            .Select(route => new
            {
                Route = route,
                Rank = Array.IndexOf(
                    preferredThemeIds,
                    route.ThemeId)
            })
            .Where(item => item.Rank >= 0)
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Route.Id)
            .Take(limit)
            .Select(item => new RecommendedRouteDto(
                item.Rank + 1,
                item.Route))
            .ToList();
    }
}