using System.Text.Json.Serialization;
using ThemeTrail.DataImporter.Routing;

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
    IReadOnlyList<CatalogRoute> Routes,
    string? Description = null,
    CatalogImage? Image = null);

public sealed record CatalogRoute(
    string Slug,
    string Theme,
    string Title,
    string? Subtitle,
    string Description,
    int? DistanceMeters,
    int? DurationMinutes,
    CatalogImage? Image,
    IReadOnlyList<CatalogPlace> Places,
    CatalogPath? Path = null);

/// <summary>
/// Real pedestrian path through the ordered stops of a route, computed once at catalog build time.
/// Coordinates are [latitude, longitude] pairs rounded to six decimals.
/// </summary>
public sealed record CatalogPath(
    [property: JsonConverter(typeof(CoordinateListConverter))] IReadOnlyList<double[]> Coordinates,
    int DistanceMeters,
    int DurationMinutes,
    string Source,
    string Attribution);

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
