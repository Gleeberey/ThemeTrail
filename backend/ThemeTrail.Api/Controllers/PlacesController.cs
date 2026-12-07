using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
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