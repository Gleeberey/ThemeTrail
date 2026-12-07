namespace ThemeTrail.DataImporter.Wikidata;

/// <summary>The subset of a Wikidata item that the importer uses.</summary>
public sealed record WikidataEntity(
    string Id,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyDictionary<string, string> SitelinkTitles,
    decimal? Latitude,
    decimal? Longitude,
    IReadOnlyList<string> ImageFiles,
    string? StreetAddress,
    string? StreetId,
    string? HouseNumber,
    string? DistrictId)
{
    public string? ImageFile => ImageFiles.Count > 0 ? ImageFiles[0] : null;

    public string? Label(string language) => Labels.TryGetValue(language, out var v) ? v : null;
}
