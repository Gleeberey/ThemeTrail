namespace ThemeTrail.DataImporter.Models;

/// <summary>Enriched output (data/enriched/catalog.json), the only input of the import step.</summary>
public sealed record Catalog(
    int SchemaVersion,
    DateTimeOffset FetchedAtUtc,
    string Generator,
    IReadOnlyList<CatalogCity> Cities);

public sealed record CatalogCity(
    string Name,
    string? NameRu,
    string CountryCode,
    string WikidataId,
    decimal? Latitude,
    decimal? Longitude,
    IReadOnlyList<CatalogRoute> Routes);

public sealed record CatalogRoute(
    string Slug,
    string Theme,
    string Title,
    string? Subtitle,
    string Description,
    int? DistanceMeters,
    int? DurationMinutes,
    CatalogImage? Image,
    IReadOnlyList<CatalogPlace> Places);

public sealed record CatalogPlace(
    string WikidataId,
    string Name,
    string NameSource,
    string Description,
    string Address,
    string AddressSource,
    decimal? Latitude,
    decimal? Longitude,
    string SourceUrl,
    string WikidataUrl,
    CatalogImage? Image,
    LegacyPlaceMatch? Legacy);

/// <summary>A Wikimedia Commons image with everything needed for a license compliant attribution.</summary>
public sealed record CatalogImage(
    string FileName,
    string Url,
    string SourcePageUrl,
    string? Author,
    string License,
    string? LicenseUrl);
