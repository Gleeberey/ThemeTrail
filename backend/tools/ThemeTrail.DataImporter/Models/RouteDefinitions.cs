namespace ThemeTrail.DataImporter.Models;

/// <summary>Curated input (data/curation/routes.json): which routes exist and which places they contain.</summary>
public sealed record RouteDefinitions(int SchemaVersion, IReadOnlyList<CityDefinition> Cities);

/// <param name="Description">Original Russian description of the city written from facts.</param>
/// <param name="ImageFile">Optional Commons file used as the city photo instead of the Wikidata P18 image.</param>
public sealed record CityDefinition(
    string Name,
    string CountryCode,
    string WikidataId,
    IReadOnlyList<RouteDefinition> Routes,
    string? Description = null,
    string? ImageFile = null);

public sealed record RouteDefinition(
    string Slug,
    string Theme,
    string Title,
    string? Subtitle,
    string Description,
    IReadOnlyList<PlaceDefinition> Places);

/// <param name="WikidataId">Wikidata QID of the place (the identity used for upserts).</param>
/// <param name="Description">Original Russian description written from facts.</param>
/// <param name="Name">Optional curated Russian name; overrides the fetched label.</param>
/// <param name="ImageFile">Optional Commons file used instead of the Wikidata P18 image.</param>
/// <param name="Address">Optional curated address; overrides the Wikidata derived address.</param>
/// <param name="Legacy">Optional pointer to a pre-existing (QID-less) database row that this place adopts.</param>
public sealed record PlaceDefinition(
    string WikidataId,
    string Description,
    string? Name = null,
    string? ImageFile = null,
    string? Address = null,
    LegacyPlaceMatch? Legacy = null);

public sealed record LegacyPlaceMatch(string Name, string Address);
