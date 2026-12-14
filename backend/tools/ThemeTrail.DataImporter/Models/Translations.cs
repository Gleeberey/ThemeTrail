namespace ThemeTrail.DataImporter.Models;

/// <summary>
/// Translations of one locale (data/translations/{locale}.json). Every section is optional and an absent
/// entry means "not translated". Russian is the base language and never appears here.
/// </summary>
/// <param name="Source">ai-assisted or curated: where the texts of the file come from.</param>
/// <param name="Themes">Keyed by theme slug.</param>
/// <param name="Cities">Keyed by the Wikidata id of the city.</param>
/// <param name="Routes">Keyed by "&lt;city Wikidata id&gt;/&lt;route slug&gt;".</param>
/// <param name="Places">Keyed by the Wikidata id of the place.</param>
public sealed record TranslationFile(
    string Locale,
    string Source,
    IReadOnlyDictionary<string, ThemeTranslation?>? Themes = null,
    IReadOnlyDictionary<string, CityTranslation?>? Cities = null,
    IReadOnlyDictionary<string, RouteTranslation?>? Routes = null,
    IReadOnlyDictionary<string, PlaceTranslation?>? Places = null);

public sealed record ThemeTranslation(string? Name, string? Description = null);

public sealed record CityTranslation(string? Description);

public sealed record RouteTranslation(string? Title, string? Subtitle, string? Description);

public sealed record PlaceTranslation(string? Description);

/// <summary>Wikidata labels of the city and place items in the interface languages (data/enriched/labels.json).</summary>
/// <param name="Labels">Wikidata id, then locale, then label.</param>
public sealed record LabelsFile(
    DateTimeOffset FetchedAtUtc,
    string Source,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Labels);

/// <summary>A translation file together with the file name it was read from.</summary>
public sealed record LoadedTranslation(string FileName, TranslationFile File);
