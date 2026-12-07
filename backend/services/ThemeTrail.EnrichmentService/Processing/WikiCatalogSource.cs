using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Routing;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.EnrichmentService.Processing;

/// <summary>
/// Production source: the data importer's fetch and path steps for a single city. The HttpClient carries the
/// descriptive User-Agent, a timeout and the importer's retry handler (see Program.cs).
/// </summary>
public sealed class WikiCatalogSource(HttpClient http, TimeProvider time) : ICatalogSource
{
    public const string UserAgent = "ThemeTrail-EnrichmentService/1.0 (https://github.com/Gleeberey/ThemeTrail)";

    public async Task<Catalog> BuildAsync(CityDefinition city, CancellationToken ct)
    {
        var definitions = new RouteDefinitions(1, [city]);
        var fetcher = new CatalogFetcher(new WikidataClient(http), new CommonsClient(http), time);
        var catalog = await fetcher.FetchAsync(definitions, TextWriter.Null, ct);
        return await new PathBuilder(new OsrmClient(http)).ApplyAsync(catalog, TextWriter.Null, ct);
    }
}
