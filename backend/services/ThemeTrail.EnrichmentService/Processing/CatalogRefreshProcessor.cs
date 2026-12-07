using Microsoft.Extensions.Logging;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.DataImporter.Validation;

namespace ThemeTrail.EnrichmentService.Processing;

public abstract record ProcessingResult
{
    /// <summary>
    /// The message id was handled before: nothing is imported again, but <see cref="Event"/> is re-announced
    /// so that a crash between commit and publish is repaired by redelivery. The event carries zero changes.
    /// </summary>
    public sealed record Duplicate(CatalogUpdated Event) : ProcessingResult;

    /// <summary>The city was refreshed; <see cref="Event"/> must be published.</summary>
    public sealed record Updated(CatalogUpdated Event) : ProcessingResult;
}

/// <summary>Refreshes one city: look it up, fetch, validate, compute paths, import (transactionally, idempotently).</summary>
public sealed class CatalogRefreshProcessor(
    IImportStore store,
    IRouteDefinitionsProvider definitions,
    ICatalogSource source,
    TimeProvider time,
    ILogger<CatalogRefreshProcessor> logger)
{
    public async Task<ProcessingResult> ProcessAsync(CatalogRefreshRequested command, CancellationToken ct)
    {
        if (await store.IsProcessedAsync(command.MessageId, ct))
        {
            logger.LogInformation("Message {MessageId} was already processed; re-announcing.", command.MessageId);
            return new ProcessingResult.Duplicate(Reannounce(command));
        }

        var city = await store.FindCityAsync(command.CityId, ct)
            ?? throw new PermanentFailureException($"City {command.CityId} does not exist.");
        var definition = await definitions.FindCityAsync(city.Name, city.CountryCode, ct)
            ?? throw new PermanentFailureException(
                $"City {city.Name} ({city.CountryCode}) has no curated route definitions.");

        var catalog = await source.BuildAsync(definition, ct);

        var validation = CatalogValidator.Validate(catalog);
        if (!validation.IsValid)
            throw new PermanentFailureException(
                $"The fetched catalog of {city.Name} is invalid ({validation.Errors.Count} errors); first: {validation.Errors[0]}");

        try
        {
            var report = await store.ImportAsync(catalog, command.MessageId, ct);
            logger.LogInformation("Imported {City}: {Report}", city.Name, report);
            return new ProcessingResult.Updated(new CatalogUpdated(
                Guid.NewGuid(),
                command.MessageId,
                city.Id,
                report.RoutesInserted + report.RoutesUpdated,
                report.PlacesInserted + report.PlacesAdopted + report.PlacesUpdated,
                time.GetUtcNow()));
        }
        catch (DuplicateMessageException)
        {
            logger.LogInformation("Message {MessageId} was processed concurrently; rolled back.", command.MessageId);
            return new ProcessingResult.Duplicate(Reannounce(command));
        }
    }

    // RoutesChanged = PlacesChanged = 0 means "already applied, re-announced". Subscribers only invalidate
    // their cache for the city, which is idempotent.
    private CatalogUpdated Reannounce(CatalogRefreshRequested command) =>
        new(Guid.NewGuid(), command.MessageId, command.CityId, 0, 0, time.GetUtcNow());
}
