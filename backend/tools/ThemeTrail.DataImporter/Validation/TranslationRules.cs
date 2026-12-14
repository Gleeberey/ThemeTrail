using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Validation;

public static class TranslationRules
{
    /// <summary>Interface languages except the base language (Russian), in the order of the reports.</summary>
    public static readonly IReadOnlyList<string> Locales = ["en", "lt", "pl", "de", "it", "fr", "es"];

    public static readonly IReadOnlyList<string> Sources = ["wikidata", "ai-assisted", "curated"];

    public const string LabelsRelative = "labels.json";
    public const string TranslationsRelative = "data/translations";

    public static bool IsBlank(string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>Reads every *.json file of the directory (a missing directory means no translations).</summary>
    public static async Task<IReadOnlyList<LoadedTranslation>> LoadFilesAsync(string directory, CancellationToken ct)
    {
        var result = new List<LoadedTranslation>();
        if (!Directory.Exists(directory)) return result;
        foreach (var path in Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            result.Add(new LoadedTranslation(
                Path.GetFileName(path), Json.Read<TranslationFile>(await File.ReadAllTextAsync(path, ct))));
        return result;
    }

    public static async Task<LabelsFile?> LoadLabelsAsync(string path, CancellationToken ct) =>
        File.Exists(path) ? Json.Read<LabelsFile>(await File.ReadAllTextAsync(path, ct)) : null;

    /// <summary>The distinct theme slugs, "cityQid/routeSlug" keys, city and place QIDs of the catalog.</summary>
    public static (IReadOnlySet<string> Themes, IReadOnlySet<string> Routes, IReadOnlySet<string> Cities, IReadOnlySet<string> Places)
        Keys(Catalog catalog)
    {
        var routes = catalog.Cities.SelectMany(c => c.Routes.Select(r => (c, r))).ToList();
        return (
            routes.Select(x => x.r.Theme).ToHashSet(StringComparer.Ordinal),
            routes.Select(x => $"{x.c.WikidataId}/{x.r.Slug}").ToHashSet(StringComparer.Ordinal),
            catalog.Cities.Select(c => c.WikidataId).ToHashSet(StringComparer.Ordinal),
            routes.SelectMany(x => x.r.Places).Select(p => p.WikidataId).ToHashSet(StringComparer.Ordinal));
    }
}
