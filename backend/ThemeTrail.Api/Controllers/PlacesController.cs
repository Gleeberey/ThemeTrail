using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/places")]
public class PlacesController : ControllerBase
{
    private readonly IPlaceService _placeService;

    public PlacesController(IPlaceService placeService)
    {
        _placeService = placeService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyList<PlaceDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PlaceDto>>> GetPlaces(
        [FromQuery]
        [Range(1, int.MaxValue)]
        int? cityId,
        CancellationToken cancellationToken)
    {
        var places = await _placeService.GetPlacesAsync(
            cityId,
            cancellationToken);

        return Ok(places);
    }

    /// <summary>
    /// Route through a custom list of catalog places, in the given order, for one travel mode. Same shape as
    /// the directions of a catalog route, with a null routeId.
    /// </summary>
    /// <param name="ids">Comma-separated place ids, 2 to 12, no duplicates, in visiting order.</param>
    /// <param name="mode">walking (default), cycling or driving.</param>
    /// <param name="directionsService">Directions service.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <response code="200">The computed route; it may be up to a day old.</response>
    /// <response code="400">The ids or the mode are invalid.</response>
    /// <response code="404">A place does not exist, or no route connects the places with this mode.</response>
    /// <response code="422">The places belong to different cities or a place has no coordinates.</response>
    /// <response code="503">The routing provider is unavailable; the rest of the API keeps working.</response>
    [HttpGet("directions")]
    [ProducesResponseType(typeof(DirectionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DirectionsDto>> GetPlacesDirections(
        [FromQuery] string? ids,
        [FromQuery] string? mode,
        [FromServices] IDirectionsService directionsService,
        CancellationToken cancellationToken)
    {
        if (!PlaceIdList.TryParse(ids, out var placeIds, out var idsError))
        {
            ModelState.AddModelError(nameof(ids), idsError);
        }

        if (!TravelModes.TryParse(mode, out var travelMode))
        {
            ModelState.AddModelError(nameof(mode), $"mode must be one of: {string.Join(", ", TravelModes.Names)}.");
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        DirectionsLookup lookup;
        try
        {
            lookup = await directionsService.GetPlacesDirectionsAsync(placeIds, travelMode, cancellationToken);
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
                detail: $"No {travelMode.ToName()} route connects these places."),
            DirectionsLookupStatus.DifferentCities => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Unprocessable Entity",
                detail: "All places must belong to the same city"),
            DirectionsLookupStatus.MissingCoordinates => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Unprocessable Entity",
                detail: $"Place {lookup.PlaceId} has no coordinates"),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Place not found"),
        };
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(
        typeof(PlaceDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceDto>> GetPlaceById(
        [FromRoute]
        [Range(1, int.MaxValue)]
        int id,
        CancellationToken cancellationToken)
    {
        var place = await _placeService.GetPlaceByIdAsync(
            id,
            cancellationToken);

        if (place is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Place not found");
        }

        return Ok(place);
    }
}