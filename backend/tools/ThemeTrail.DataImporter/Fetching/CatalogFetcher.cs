using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Fetching;

public sealed class CatalogFetcher(WikidataClient wikidata, CommonsClient commons, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<Catalog> FetchAsync(
        RouteDefinitions definitions, TextWriter log, CancellationToken cancellationToken)
    {
        var placeIds = definitions.Cities
            .SelectMany(c => c.Routes).SelectMany(r => r.Places).Select(p => p.WikidataId);
        var cityIds = definitions.Cities.Select(c => c.WikidataId);

        await log.WriteLineAsync("Fetching Wikidata items...");
        var entities = await wikidata.GetEntitiesAsync(placeIds.Concat(cityIds), labelsOnly: false, cancellationToken);

        var missing = placeIds.Concat(cityIds).Where(id => !entities.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0)
            throw new InvalidDataException($"Wikidata items not found: {string.Join(", ", missing)}");

        // Streets and districts referenced by addresses (labels only).
        var referenced = entities.Values
            .SelectMany(e => new[] { e.StreetId, e.DistrictId })
            .Where(id => id is not null && !entities.ContainsKey(id))
            .Select(id => id!)
            .Distinct()
            .ToList();
        await log.WriteLineAsync($"Fetching labels of {referenced.Count} referenced items (streets, districts)...");
        var referencedLabels = referenced.Count == 0
            ? new Dictionary<string, WikidataEntity>()
            : (IReadOnlyDictionary<string, WikidataEntity>)await wikidata.GetEntitiesAsync(referenced, labelsOnly: true, cancellationToken);

        var files = definitions.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places)
            .SelectMany(p => CatalogBuilder.ImageCandidates(p, entities[p.WikidataId]))
            .Concat(definitions.Cities.SelectMany(c => CatalogBuilder.CityImageCandidates(c, entities[c.WikidataId])))
            .Distinct()
            .ToList();
        await log.WriteLineAsync($"Fetching license metadata of {files.Count} Commons files...");
        var images = await commons.GetImageInfoAsync(files, cancellationToken);

        var catalog = CatalogBuilder.Build(definitions, entities, referencedLabels, images, _time.GetUtcNow());
        var places = catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).ToList();
        await log.WriteLineAsync(
            $"Catalog: {catalog.Cities.Count} cities, {catalog.Cities.Sum(c => c.Routes.Count)} routes, {places.Count} places, "
            + $"{places.Count(p => p.Image is not null)} with images; {catalog.Cities.Count(c => c.Image is not null)} city photos.");
        return catalog;
    }
}
