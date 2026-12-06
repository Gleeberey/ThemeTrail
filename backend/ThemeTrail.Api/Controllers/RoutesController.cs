using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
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
}