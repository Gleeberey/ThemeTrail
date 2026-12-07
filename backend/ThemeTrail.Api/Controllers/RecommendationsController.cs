using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/routes/recommendations")]
public class RecommendationsController : ControllerBase
{
    private readonly IRecommendationService _recommendationService;

    public RecommendationsController(
        IRecommendationService recommendationService)
    {
        _recommendationService = recommendationService;
    }

    [HttpPost]
    [ProducesResponseType(
        typeof(IReadOnlyList<RecommendedRouteDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<IReadOnlyList<RecommendedRouteDto>>>
        Recommend(
            [FromBody] RecommendationRequestDto request,
            CancellationToken cancellationToken)
    {
        var recommendations =
            await _recommendationService.RecommendAsync(
                request,
                cancellationToken);

        return Ok(recommendations);
    }
}