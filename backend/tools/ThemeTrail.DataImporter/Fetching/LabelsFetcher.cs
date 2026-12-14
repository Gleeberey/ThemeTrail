using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Validation;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Fetching;

/// <summary>Fetches the Wikidata labels (CC0) of every city and place of the catalog in the interface languages.</summary>
public sealed class LabelsFetcher(WikidataClient wikidata)
{
    public const string Source = "Wikidata (CC0)";

    public async Task<LabelsFile> FetchAsync(Catalog catalog, TextWriter log, CancellationToken ct)
    {
        var (_, _, cities, places) = TranslationRules.Keys(catalog);
        var ids = cities.Concat(places).Order(StringComparer.Ordinal).ToList();
        await log.WriteLineAsync($"Fetching labels of {ids.Count} items in {TranslationRules.Locales.Count} languages...");

        var entities = await wikidata.GetEntitiesAsync(ids, labelsOnly: true, ct, TranslationRules.Locales);
        var labels = new SortedDictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!entities.TryGetValue(id, out var entity)) continue;
            var byLocale = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var locale in TranslationRules.Locales)
            {
                if (entity.Label(locale) is { } label && !TranslationRules.IsBlank(label)) byLocale[locale] = label;
            }
            if (byLocale.Count > 0) labels[id] = byLocale;
        }
        return new LabelsFile(DateTimeOffset.UtcNow, Source, labels);
    }
}
