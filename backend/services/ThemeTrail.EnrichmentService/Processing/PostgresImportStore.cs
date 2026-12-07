using Microsoft.Extensions.Configuration;
using Npgsql;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.EnrichmentService.Processing;

public sealed class PostgresImportStore(IConfiguration configuration) : IImportStore
{
    private string ConnectionString =>
        configuration.GetConnectionString(EnrichmentOptions.ImporterConnectionName) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                $"Connection string '{EnrichmentOptions.ImporterConnectionName}' (themetrail_importer role) is not configured.");

    public async Task<CityRef?> FindCityAsync(int cityId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT name, country_code FROM cities WHERE id = @id", connection);
        cmd.Parameters.AddWithValue("id", cityId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new CityRef(cityId, reader.GetString(0), reader.GetString(1).Trim()) : null;
    }

    public async Task<bool> IsProcessedAsync(Guid messageId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM processed_message WHERE message_id = @id)", connection);
        cmd.Parameters.AddWithValue("id", messageId);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public Task<ImportReport> ImportAsync(Catalog catalog, Guid messageId, CancellationToken ct) =>
        new CatalogImporter().ImportAsync(
            ConnectionString, catalog, new ImportOptions(), TextWriter.Null, ct,
            async (connection, transaction, token) =>
            {
                await using var cmd = new NpgsqlCommand(
                    "INSERT INTO processed_message (message_id) VALUES (@id) ON CONFLICT (message_id) DO NOTHING",
                    connection, transaction);
                cmd.Parameters.AddWithValue("id", messageId);
                if (await cmd.ExecuteNonQueryAsync(token) == 0) throw new DuplicateMessageException(messageId);
            });
}
