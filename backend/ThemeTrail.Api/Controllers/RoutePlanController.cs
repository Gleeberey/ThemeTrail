using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/routes/plan")]
public class RoutePlanController(IRoutePlanService planService) : ControllerBase
{
    /// <summary>
    /// Plans a walk from a start point within a time budget: chooses places of the city's routes of the theme and
    /// orders them (nearest place first, then 2-opt). The start point is used only for this answer: it is not
    /// stored, logged, traced or used in a cache key.
    /// </summary>
    /// <response code="200">The planned walk. <c>approximate</c> is true when walking times are estimated.</response>
    /// <response code="400">The request is invalid (duration outside 60–180 minutes, coordinates out of range).</response>
    /// <response code="404">The city has no places of this theme (<c>reason</c>: <c>no-places</c>).</response>
    /// <response code="422">The start is too far from the city (<c>start-too-far</c>) or no place fits the budget (<c>budget-too-short</c>).</response>
    [HttpPost]
    [ProducesResponseType(typeof(RoutePlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RoutePlanDto>> Plan(
        [FromBody] RoutePlanRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await planService.PlanAsync(request, cancellationToken);

        return result.Status switch
        {
            RoutePlanStatus.Planned => Ok(result.Plan),
            RoutePlanStatus.NoPlaces => Reason(
                StatusCodes.Status404NotFound, "Not Found", "no-places",
                "The city has no places of this theme."),
            RoutePlanStatus.StartTooFar => Reason(
                StatusCodes.Status422UnprocessableEntity, "Unprocessable Entity", "start-too-far",
                $"The start is {result.DistanceMeters} m from the nearest place of the route; choose a start in the city.",
                ("distanceMeters", result.DistanceMeters)),
            _ => Reason(
                StatusCodes.Status422UnprocessableEntity, "Unprocessable Entity", "budget-too-short",
                "No place can be reached and visited within this time; choose more time or another start.",
                ("neededMinutes", result.NeededMinutes)),
        };
    }

    private ObjectResult Reason(int status, string title, string reason, string detail,
        params (string Key, object? Value)[] extra)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title, detail: detail);
        problem.Extensions["reason"] = reason;
        foreach (var (key, value) in extra)
        {
            if (value is not null) problem.Extensions[key] = value;
        }
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
