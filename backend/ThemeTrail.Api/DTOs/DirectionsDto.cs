namespace ThemeTrail.Api.DTOs;

/// <summary>
/// A route through the stops computed for one travel mode. Coordinates are [latitude, longitude].
/// Durations are the routing profile's estimates; they do not include live traffic.
/// </summary>
public record DirectionsDto(
    int? RouteId,
    string Mode,
    int DistanceMeters,
    int DurationSeconds,
    IReadOnlyList<double[]> Coordinates,
    IReadOnlyList<DirectionsLegDto> Legs,
    IReadOnlyList<DirectionsStopDto> Stops,
    int SkippedPlaces,
    bool TrafficAware,
    string Provider,
    string Attribution
);

/// <summary>The part of the route between two consecutive stops.</summary>
public record DirectionsLegDto(int FromPlaceId, int ToPlaceId, int DistanceMeters, int DurationSeconds);

/// <summary>
/// Where the route reaches a place. <see cref="AccessPoint"/> is the nearest point of the mode's network
/// according to the routing data; when it is farther than the threshold, <see cref="FinishOnFoot"/> is true and
/// <see cref="WalkingDistanceMeters"/> is the straight-line distance still to cover on foot.
/// </summary>
public record DirectionsStopDto(
    int PlaceId,
    int Order,
    double[] AccessPoint,
    int WalkingDistanceMeters,
    bool FinishOnFoot
);
