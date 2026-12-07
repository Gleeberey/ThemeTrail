using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.Middleware;

namespace ThemeTrail.Api.Admin;

/// <summary>Accepted refresh command.</summary>
/// <param name="MessageId">Id of the published command (correlates with the later CatalogUpdated event).</param>
/// <param name="CityId">City to be refreshed.</param>
public sealed record RefreshAcceptedDto(Guid MessageId, int CityId);

[ApiController]
[Route("api/admin/catalog")]
[EnableRateLimiting(AdminApiKey.RateLimitPolicy)]
public class AdminCatalogController(
    ThemeTrailDbContext context,
    ICatalogRefreshPublisher publisher,
    IOptions<AdminOptions> options) : ControllerBase
{
    [HttpPost("{cityId:int}/refresh")]
    [EndpointSummary("Request an asynchronous refresh of a city's catalog.")]
    [EndpointDescription(
        "Requires the X-Admin-Key header (security scheme AdminApiKey). Publishes a CatalogRefreshRequested command; "
        + "the Enrichment service performs the import and the API cache of the city is invalidated when it finishes. "
        + "404 is returned both when the city does not exist and when no admin key is configured on the server "
        + "(the endpoint is then hidden); 503 when the message broker is not configured or unavailable; "
        + "429 when the rate limit is exceeded.")]
    [ProducesResponseType(typeof(RefreshAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<RefreshAcceptedDto>> RefreshCity(
        [FromRoute][Range(1, int.MaxValue)] int cityId,
        CancellationToken cancellationToken)
    {
        var configuredKey = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: "Resource not found");
        }

        if (!Request.Headers.TryGetValue(AdminApiKey.HeaderName, out var provided) || provided.Count != 1)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: $"The {AdminApiKey.HeaderName} header is required.");
        }

        if (!AdminApiKey.IsValid(provided[0], configuredKey))
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "The admin key is not valid.");
        }

        if (!publisher.IsEnabled)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Catalog refresh is not available: messaging is not configured.");
        }

        if (!await context.Cities.AsNoTracking().AnyAsync(city => city.Id == cityId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: "City not found");
        }

        try
        {
            var command = await publisher.PublishRefreshAsync(
                cityId, CorrelationIdMiddleware.GetCorrelationId(HttpContext), cancellationToken);

            return Accepted(new RefreshAcceptedDto(command.MessageId, command.CityId));
        }
        catch (MessagePublishException)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "The refresh request could not be delivered. Try again later.");
        }
    }
}
