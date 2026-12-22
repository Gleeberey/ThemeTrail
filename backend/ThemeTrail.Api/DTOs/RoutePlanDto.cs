using System.ComponentModel.DataAnnotations;

namespace ThemeTrail.Api.DTOs;

/// <summary>
/// Request of an automatically planned walk. The start point is used only to compute this answer: it is not
/// stored, logged, traced or used in a cache key.
/// </summary>
public class RoutePlanRequestDto
{
    [Range(1, int.MaxValue)]
    public int CityId { get; set; }

    [Range(1, int.MaxValue)]
    public int ThemeId { get; set; }

    [Required]
    public PlanStartDto? Start { get; set; }

    /// <summary>Time budget of the whole walk (walking and visits), in minutes.</summary>
    [Range(60, 180)]
    public int DurationMinutes { get; set; }
}

public class PlanStartDto
{
    [Range(-90.0, 90.0)]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0)]
    public double Longitude { get; set; }
}

/// <summary>One place of a planned walk with the walk to it from the previous point.</summary>
public record PlannedStopDto(
    int Order,
    RoutePlaceDto Place,
    int WalkingSecondsFromPrevious,
    int DistanceMetersFromPrevious
);

/// <summary>
/// A planned walk. <see cref="TotalMinutes"/> = <see cref="WalkingMinutes"/> + <see cref="StopMinutes"/>.
/// <see cref="Approximate"/> is true when the routing provider was unavailable and the walking times are an
/// estimate from coordinates. <see cref="Notice"/> is <c>time-left</c> (much of the budget is unused and every
/// place of the theme is already in the walk), <c>places-left</c> (some places of the theme did not fit) or null.
/// <see cref="Coordinates"/> is the walking line from the start ([latitude, longitude]); empty when unavailable.
/// </summary>
public record RoutePlanDto(
    int CityId,
    int ThemeId,
    int BudgetMinutes,
    int WalkingMinutes,
    int StopMinutes,
    int TotalMinutes,
    int MinutesPerStop,
    int DistanceMeters,
    bool Approximate,
    string? Notice,
    int CandidateCount,
    IReadOnlyList<PlannedStopDto> Stops,
    IReadOnlyList<double[]> Coordinates,
    string Provider,
    string Attribution
);
