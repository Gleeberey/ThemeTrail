namespace ThemeTrail.Api.DTOs;

public record PlaceDto(
    int Id,
    int CityId,
    string CityName,
    string Name,
    string Description,
    string Address,
    decimal? Latitude,
    decimal? Longitude,
    string? ImageUrl,
    string? ImageAlt,
    string? SourceUrl,
    string? WikidataId,
    ImageAttributionDto? ImageAttribution,
    string ContentLocale = "ru",
    DateTimeOffset? DataCheckedAt = null
);
