using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/routes")]
public class RoutesController : ControllerBase
{
    private readonly IRouteService _routeService;

    public RoutesController(IRouteService routeService)
    {
        _routeService = routeService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyList<RouteDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<RouteDto>>> GetRoutes(
        [FromQuery] RouteQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var routes = await _routeService.GetRoutesAsync(
            parameters,
            cancellationToken);

        return Ok(routes);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(
        typeof(RouteDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RouteDto>> GetRouteById(
        [FromRoute]
        [Range(1, int.MaxValue)]
        int id,
        CancellationToken cancellationToken)
    {
        var route = await _routeService.GetRouteByIdAsync(
            id,
            cancellationToken);

        if (route is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Route not found");
        }

        return Ok(route);
    }

    /// <summary>
    /// Route through the stops of a catalog route for one travel mode, computed with the FOSSGIS OSRM
    /// profile of that mode (foot, bike or car). Durations are profile estimates without live traffic.
    /// </summary>
    /// <param name="id">Route id.</param>
    /// <param name="mode">walking (default), cycling or driving.</param>
    /// <param name="directionsService">Directions service.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="200">The computed route; it may be up to a day old.</response>
    /// <response code="400">The mode is not supported.</response>
    /// <response code="404">The route does not exist, or no route connects its stops with this mode.</response>
    /// <response code="422">The route has fewer than two places with coordinates.</response>
    /// <response code="503">The routing provider is unavailable; the rest of the API keeps working.</response>
    [HttpGet("{id:int}/directions")]
    [ProducesResponseType(typeof(DirectionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DirectionsDto>> GetDirections(
        [FromRoute][Range(1, int.MaxValue)] int id,
        [FromQuery] string? mode,
        [FromServices] IDirectionsService directionsService,
        CancellationToken cancellationToken)
    {
        if (!TravelModes.TryParse(mode, out var travelMode))
        {
            ModelState.AddModelError(nameof(mode), $"mode must be one of: {string.Join(", ", TravelModes.Names)}.");
            return ValidationProblem(ModelState);
        }

        DirectionsLookup lookup;
        try
        {
            lookup = await directionsService.GetRouteDirectionsAsync(id, travelMode, cancellationToken);
        }
        catch (RoutingUnavailableException)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Directions are temporarily unavailable.");
        }

        return lookup.Status switch
        {
            DirectionsLookupStatus.Found => Ok(lookup.Directions),
            DirectionsLookupStatus.NoRoute => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No Route",
                detail: $"No {travelMode.ToName()} route connects the places of this route."),
            DirectionsLookupStatus.NotEnoughStops => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Unprocessable Entity",
                detail: "The route has fewer than two places with coordinates."),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Route not found"),
        };
    }
}