using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Services;
using ThemeTrail.Api.Weather;

namespace ThemeTrail.Api.Controllers;

[ApiController]
[Route("api/weather")]
public class WeatherController : ControllerBase
{
    private readonly IWeatherService _weatherService;

    public WeatherController(IWeatherService weatherService)
    {
        _weatherService = weatherService;
    }

    /// <summary>Current weather and hourly forecast for the centre of a city (data by Open-Meteo.com, CC BY 4.0).</summary>
    /// <param name="cityId">Id of the city from GET /api/cities.</param>
    /// <response code="200">The forecast; it may be up to 15 minutes old (see fetchedAtUtc).</response>
    /// <response code="400">cityId is missing or not a positive integer.</response>
    /// <response code="404">The city does not exist or has no coordinates.</response>
    /// <response code="503">The weather provider is unavailable; the rest of the API keeps working.</response>
    [HttpGet]
    [ProducesResponseType(typeof(WeatherDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<WeatherDto>> GetWeather(
        [FromQuery, Required, Range(1, int.MaxValue)] int? cityId,
        CancellationToken cancellationToken)
    {
        WeatherLookup lookup;
        try
        {
            lookup = await _weatherService.GetWeatherAsync(cityId!.Value, cancellationToken);
        }
        catch (WeatherUnavailableException)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Weather data are temporarily unavailable.");
        }

        return lookup.Status switch
        {
            WeatherLookupStatus.Found => Ok(lookup.Weather),
            WeatherLookupStatus.CityWithoutCoordinates => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "No coordinates are known for this city, so no forecast is available."),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "City not found"),
        };
    }
}
