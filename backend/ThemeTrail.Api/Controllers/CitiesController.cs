using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/cities")]
public class CitiesController : ControllerBase
{
    private readonly ICityService _cityService;

    public CitiesController(ICityService cityService)
    {
        _cityService = cityService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyList<CityDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CityDto>>> GetCities(
        CancellationToken cancellationToken)
    {
        var cities = await _cityService.GetCitiesAsync(
            cancellationToken);

        return Ok(cities);
    }
}