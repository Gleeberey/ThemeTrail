using Npgsql;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Validation;

namespace ThemeTrail.DataImporter.Importing;

public sealed class TranslationImportReport
{
    public int Inserted { get; set; }
    public int Updated { get; set; }
    public int Deleted { get; set; }
    public int Unchanged { get; set; }

    /// <summary>Translations whose city, route, place or theme is not in the database (not imported yet).</summary>
    public int Skipped { get; set; }

    public int TotalChanges => Inserted + Updated + Deleted;

    public override string ToString() =>
        $"translations +{Inserted} ~{Updated} -{Deleted} ={Unchanged}; skipped (not in database) {Skipped}";
}

/// <summary>
/// Replaces the translations of the catalog entities in one transaction: upserts what the inputs contain
/// (writing only rows that differ) and deletes the rows whose translation is no longer in the inputs.
/// </summary>
public static class TranslationImporter
{
    private sealed record Table(string Name, string IdColumn, string[] Columns, string Upsert);

    private static readonly Table Themes = new("theme_translations", "theme_id", ["name", "description", "source"],
        "INSERT INTO theme_translations AS t (theme_id, locale, name, description, source) VALUES (@id, @l, @v0, @v1, @v2)");

    private static readonly Table Cities = new("city_translations", "city_id",
        ["name", "name_source", "description", "description_source"],
        "INSERT INTO city_translations AS t (city_id, locale, name, name_source, description, description_source) VALUES (@id, @l, @v0, @v1, @v2, @v3)");

    private static readonly Table Routes = new("route_translations", "route_id", ["title", "subtitle", "description", "source"],
        "INSERT INTO route_translations AS t (route_id, locale, title, subtitle, description, source) VALUES (@id, @l, @v0, @v1, @v2, @v3)");

    private static readonly Table Places = new("place_translations", "place_id",
        ["name", "name_source", "description", "description_source"],
        "INSERT INTO place_translations AS t (place_id, locale, name, name_source, description, description_source) VALUES (@id, @l, @v0, @v1, @v2, @v3)");

    private sealed record Desired(int Id, string Locale, string?[] Values);

    public static async Task<TranslationImportReport> ImportAsync(
        NpgsqlConnection connection, Catalog catalog, IReadOnlyList<TranslationFile> files, LabelsFile? labels,
        bool dryRun, TextWriter output, CancellationToken ct)
    {
        var report = new TranslationImportReport();
        await using var tx = await connection.BeginTransactionAsync(ct);
        var (themeSlugs, routeKeys, cityQids, placeQids) = TranslationRules.Keys(catalog);
        themeSlugs = themeSlugs.Concat(files.SelectMany(f => f.Themes?.Keys ?? [])).ToHashSet(StringComparer.Ordinal);

        var themeIds = await ResolveAsync(connection, tx, "SELECT id, slug FROM themes WHERE slug = ANY(@k)", themeSlugs, ct);
        var cityIds = await ResolveAsync(connection, tx, "SELECT id, wikidata_id FROM cities WHERE wikidata_id = ANY(@k)", cityQids, ct);
        var placeIds = await ResolveAsync(connection, tx, "SELECT id, wikidata_id FROM places WHERE wikidata_id = ANY(@k)", placeQids, ct);
        var routeIds = await ResolveAsync(connection, tx,
            @"SELECT r.id, c.wikidata_id || '/' || r.slug FROM routes r JOIN cities c ON c.id = r.city_id
              WHERE c.wikidata_id || '/' || r.slug = ANY(@k)", routeKeys, ct);

        var themes = new List<Desired>();
        var cities = new List<Desired>();
        var routes = new List<Desired>();
        var places = new List<Desired>();

        void Add(List<Desired> list, Dictionary<string, int> ids, string key, string locale, string?[] values)
        {
            if (ids.TryGetValue(key, out var id)) list.Add(new Desired(id, locale, values));
            else report.Skipped++;
        }

        foreach (var file in files)
        {
            var source = file.Source;
            foreach (var (slug, t) in file.Themes ?? new Dictionary<string, ThemeTranslation?>())
                if (t is not null && !TranslationRules.IsBlank(t.Name)) Add(themes, themeIds, slug, file.Locale, [t.Name, t.Description, source]);
            foreach (var (qid, t) in file.Cities ?? new Dictionary<string, CityTranslation?>())
                if (t is not null && !TranslationRules.IsBlank(t.Description)) Add(cities, cityIds, qid, file.Locale, [null, null, t.Description, source]);
            foreach (var (key, t) in file.Routes ?? new Dictionary<string, RouteTranslation?>())
                if (t is not null && !TranslationRules.IsBlank(t.Title) && !TranslationRules.IsBlank(t.Description))
                    Add(routes, routeIds, key, file.Locale, [t.Title, t.Subtitle, t.Description, source]);
            foreach (var (qid, t) in file.Places ?? new Dictionary<string, PlaceTranslation?>())
                if (t is not null && !TranslationRules.IsBlank(t.Description)) Add(places, placeIds, qid, file.Locale, [null, null, t.Description, source]);
        }

        // Names come from the Wikidata labels and merge into the rows of the descriptions.
        MergeNames(cities, cityIds, cityQids, labels);
        MergeNames(places, placeIds, placeQids, labels);
        void MergeNames(List<Desired> list, Dictionary<string, int> ids, IReadOnlySet<string> qids, LabelsFile? labelsFile)
        {
            if (labelsFile is null) return;
            foreach (var qid in qids.Order(StringComparer.Ordinal))
            {
                if (!labelsFile.Labels.TryGetValue(qid, out var byLocale) || !ids.TryGetValue(qid, out var id)) continue;
                foreach (var locale in TranslationRules.Locales)
                {
                    if (!byLocale.TryGetValue(locale, out var name) || TranslationRules.IsBlank(name)) continue;
                    var index = list.FindIndex(d => d.Id == id && d.Locale == locale);
                    if (index >= 0) list[index] = list[index] with { Values = [name, "wikidata", list[index].Values[2], list[index].Values[3]] };
                    else list.Add(new Desired(id, locale, [name, "wikidata", null, null]));
                }
            }
        }

        await SyncAsync(connection, tx, Themes, themes, themeIds.Values, report, ct);
        await SyncAsync(connection, tx, Cities, cities, cityIds.Values, report, ct);
        await SyncAsync(connection, tx, Routes, routes, routeIds.Values, report, ct);
        await SyncAsync(connection, tx, Places, places, placeIds.Values, report, ct);

        if (dryRun)
        {
            await tx.RollbackAsync(ct);
            await output.WriteLineAsync("Dry run: translations rolled back.");
        }
        else
        {
            await tx.CommitAsync(ct);
        }
        return report;
    }

    private static async Task<Dictionary<string, int>> ResolveAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, string sql, IEnumerable<string> keys, CancellationToken ct)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        cmd.Parameters.AddWithValue("k", keys.ToArray());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetString(1)] = r.GetInt32(0);
        return result;
    }

    private static async Task SyncAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Table table, List<Desired> desired, IEnumerable<int> scopeIds,
        TranslationImportReport report, CancellationToken ct)
    {
        var wanted = desired.Select(d => (d.Id, d.Locale)).ToHashSet();
        var existing = new List<(int Id, string Locale)>();
        await using (var cmd = new NpgsqlCommand($"SELECT {table.IdColumn}, locale FROM {table.Name} WHERE {table.IdColumn} = ANY(@ids)", c, tx))
        {
            cmd.Parameters.AddWithValue("ids", scopeIds.ToArray());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) existing.Add((r.GetInt32(0), r.GetString(1)));
        }

        foreach (var (id, locale) in existing.Where(e => !wanted.Contains(e)))
        {
            await using var del = new NpgsqlCommand($"DELETE FROM {table.Name} WHERE {table.IdColumn} = @id AND locale = @l", c, tx);
            del.Parameters.AddWithValue("id", id);
            del.Parameters.AddWithValue("l", locale);
            await del.ExecuteNonQueryAsync(ct);
            report.Deleted++;
        }

        var sets = string.Join(", ", table.Columns.Select(col => $"{col} = EXCLUDED.{col}"));
        var distinct = string.Join(" OR ", table.Columns.Select(col => $"t.{col} IS DISTINCT FROM EXCLUDED.{col}"));
        var sql = $"{table.Upsert} ON CONFLICT ({table.IdColumn}, locale) DO UPDATE SET {sets} WHERE {distinct} RETURNING (xmax = 0)";
        foreach (var d in desired)
        {
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            cmd.Parameters.AddWithValue("id", d.Id);
            cmd.Parameters.AddWithValue("l", d.Locale);
            for (var i = 0; i < table.Columns.Length; i++)
                cmd.Parameters.Add(new NpgsqlParameter($"v{i}", (object?)d.Values[i] ?? DBNull.Value));
            var inserted = await cmd.ExecuteScalarAsync(ct);
            if (inserted is null) report.Unchanged++;
            else if ((bool)inserted) report.Inserted++;
            else report.Updated++;
        }
    }
}
