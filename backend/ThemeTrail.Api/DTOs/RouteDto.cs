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
    int VisitOrder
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
    IReadOnlyList<RoutePlaceDto> Places
);