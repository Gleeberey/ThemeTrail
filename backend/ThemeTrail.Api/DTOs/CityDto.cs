namespace ThemeTrail.Api.DTOs;

/// <summary>A city of the catalog with its profile.</summary>
/// <param name="NameRu">Russian name; null until the catalog importer has filled the profile.</param>
/// <param name="Description">Short original Russian description of the city.</param>
/// <param name="Latitude">Latitude of the city centre (WGS 84).</param>
/// <param name="Longitude">Longitude of the city centre (WGS 84).</param>
/// <param name="ImageUrl">City photograph (Wikimedia Commons).</param>
/// <param name="ImageAttribution">Author, license and source of the photograph; shown next to it.</param>
/// <param name="DisplayName">Name of the city in the requested language (falls back to the Russian name for
/// Russian and to the base name otherwise).</param>
/// <param name="ContentLocale">Language of <paramref name="Description"/>: the requested one when a translation
/// exists, otherwise "ru".</param>
public record CityDto(
    int Id,
    string Name,
    string CountryCode,
    string? NameRu = null,
    string? Description = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    string? ImageUrl = null,
    ImageAttributionDto? ImageAttribution = null,
    string? DisplayName = null,
    string ContentLocale = "ru"
);
