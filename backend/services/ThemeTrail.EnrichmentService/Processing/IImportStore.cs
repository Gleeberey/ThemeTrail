using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.EnrichmentService.Processing;

public sealed record CityRef(int Id, string Name, string CountryCode);

/// <summary>Database access of the enrichment service (runs as the least-privilege importer role).</summary>
public interface IImportStore
{
    Task<CityRef?> FindCityAsync(int cityId, CancellationToken ct);

    Task<bool> IsProcessedAsync(Guid messageId, CancellationToken ct);

    /// <summary>
    /// Imports the catalog and records <paramref name="messageId"/> in processed_message in the same transaction.
    /// Throws <see cref="DuplicateMessageException"/> (nothing is imported) if the id was recorded concurrently.
    /// </summary>
    Task<ImportReport> ImportAsync(Catalog catalog, Guid messageId, CancellationToken ct);
}
