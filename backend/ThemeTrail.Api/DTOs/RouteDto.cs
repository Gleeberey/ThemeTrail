namespace ThemeTrail.Api.DTOs;

public record RoutePlaceDto(
    int Id,
    string Name,
    string Description,
    string Address,
    string? ImageUrl,
    string? ImageAlt,
    decimal? Latitude,
    decimal? Longitude,
    int VisitOrder,
    string? SourceUrl,
    string? WikidataId,
    ImageAttributionDto? ImageAttribution,
    string ContentLocale = "ru",
    DateTimeOffset? DataCheckedAt = null
);

public record RouteDto(
    int Id,
    int CityId,
    string CityName,
    int ThemeId,
    string ThemeSlug,
    string Slug,
    string Title,
    string? Subtitle,
    string Description,
    string? Icon,
    string? ImageUrl,
    int? DurationMinutes,
    int? DistanceMeters,
    ImageAttributionDto? ImageAttribution,
    IReadOnlyList<RoutePlaceDto> Places,
    RoutePathDto? Path = null,
    string ContentLocale = "ru"
);

/// <summary>Real walking path through the stops; each coordinate is [latitude, longitude].</summary>
public record RoutePathDto(
    IReadOnlyList<double[]> Coordinates,
    int DistanceMeters,
    int DurationMinutes,
    string Source,
    string Attribution
);