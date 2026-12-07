using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.EnrichmentService.Processing;

/// <summary>Builds the enriched catalog of one city from the external sources (Wikidata, Commons, OSRM).</summary>
public interface ICatalogSource
{
    Task<Catalog> BuildAsync(CityDefinition city, CancellationToken ct);
}
