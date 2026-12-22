using Npgsql;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Importing;

public sealed class ImportOptions
{
    /// <summary>Run everything and roll back at the end.</summary>
    public bool DryRun { get; init; }

    /// <summary>Permit a database role other than themetrail_importer (for example an admin in a throwaway database).</summary>
    public bool AllowAnyRole { get; init; }
}

/// <summary>
/// Upserts the catalog into PostgreSQL in a single transaction. It never deletes: legacy rows that
/// cannot be matched by Wikidata QID (or an explicit legacy pointer) are reported and left untouched.
/// </summary>
public sealed class CatalogImporter
{
    public const string ImporterRole = "themetrail_importer";
    private const int TemporaryOffset = 10_000;
    private const int NewRowOffset = 20_000;

    private sealed record RouteRow(
        int ThemeId, string Title, string? Subtitle, string Description, string? ImageUrl,
        int? DurationMinutes, int? DistanceMeters, string? ImageAuthor, string? ImageLicense,
        string? ImageLicenseUrl, string? ImageSourceUrl, string? PathSource, string? PathAttribution);

    private sealed record CityRow(
        string? NameRu, string? WikidataId, string? Description, decimal? Latitude, decimal? Longitude,
        string? ImageUrl, string? ImageAuthor, string? ImageLicense, string? ImageLicenseUrl, string? ImageSourceUrl);

    private sealed record PlaceRow(
        string Name, string Description, string Address, decimal? Latitude, decimal? Longitude,
        string? ImageUrl, string? ImageAlt, string? SourceUrl, string? WikidataId, string? ImageAuthor,
        string? ImageLicense, string? ImageLicenseUrl, string? ImageSourceUrl, DateTimeOffset? DataCheckedAt);

    /// <param name="beforeCommit">
    /// Optional work that runs inside the import transaction just before it is committed (the enrichment
    /// service records the processed message id here). If it throws, the whole import is rolled back.
    /// </param>
    public async Task<ImportReport> ImportAsync(
        string connectionString, Catalog catalog, ImportOptions options, TextWriter log, CancellationToken ct,
        Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task>? beforeCommit = null)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var role = (string)(await Scalar(connection, null, "SELECT current_user", ct))!;
        if (role != ImporterRole && !options.AllowAnyRole)
            throw new InvalidOperationException(
                $"Connected as '{role}', expected '{ImporterRole}'. Use the least-privilege importer role (or --allow-any-role in a throwaway database).");
        await log.WriteLineAsync($"Connected to database as role '{role}'.");

        await using var tx = await connection.BeginTransactionAsync(ct);
        var report = new ImportReport();
        var cityIds = new Dictionary<int, string>();

        foreach (var city in catalog.Cities)
        {
            var cityId = await UpsertCityAsync(connection, tx, city, report, ct);
            cityIds[cityId] = city.Name;
            foreach (var route in city.Routes)
                await UpsertRouteAsync(connection, tx, cityId, city, route, DataCheckedAt(catalog), report, log, ct);
        }

        await ReportLegacyAsync(connection, tx, cityIds, report, ct);
        if (beforeCommit is not null) await beforeCommit(connection, tx, ct);

        if (options.DryRun)
        {
            await tx.RollbackAsync(ct);
            await log.WriteLineAsync("Dry run: transaction rolled back.");
        }
        else
        {
            await tx.CommitAsync(ct);
        }
        return report;
    }

    private static async Task<int> UpsertCityAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, CatalogCity city, ImportReport report, CancellationToken ct)
    {
        int? id = null;
        CityRow? existing = null;
        await using (var cmd = Command(c, tx,
            @"SELECT id, name_ru, wikidata_id, description, latitude, longitude, image_url, image_author,
                     image_license, image_license_url, image_source_url
              FROM cities WHERE name = @n AND country_code = @c", ("n", city.Name), ("c", city.CountryCode)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (await r.ReadAsync(ct))
            {
                id = r.GetInt32(0);
                existing = new CityRow(Str(r, 1), Str(r, 2), Str(r, 3), Dec(r, 4), Dec(r, 5), Str(r, 6), Str(r, 7),
                    Str(r, 8), Str(r, 9), Str(r, 10));
            }
        }

        // A missing photo or description in the catalog never erases what the database already has.
        var image = city.Image;
        var desired = new CityRow(
            city.NameRu ?? existing?.NameRu,
            city.WikidataId,
            city.Description ?? existing?.Description,
            Round(city.Latitude) ?? existing?.Latitude,
            Round(city.Longitude) ?? existing?.Longitude,
            image is null ? existing?.ImageUrl : image.Url,
            image is null ? existing?.ImageAuthor : image.Author,
            image is null ? existing?.ImageLicense : image.License,
            image is null ? existing?.ImageLicenseUrl : image.LicenseUrl,
            image is null ? existing?.ImageSourceUrl : image.SourcePageUrl);
        if (desired.Latitude is null || desired.Longitude is null) desired = desired with { Latitude = null, Longitude = null };

        var parameters = new (string, object?)[]
        {
            ("n", city.Name), ("c", city.CountryCode), ("ru", desired.NameRu), ("qid", desired.WikidataId),
            ("desc", desired.Description), ("lat", desired.Latitude), ("lon", desired.Longitude),
            ("img", desired.ImageUrl), ("auth", desired.ImageAuthor), ("lic", desired.ImageLicense),
            ("licurl", desired.ImageLicenseUrl), ("isrc", desired.ImageSourceUrl),
        };

        if (id is null)
        {
            report.CitiesInserted++;
            return (int)(await Scalar(c, tx,
                @"INSERT INTO cities (name, country_code, name_ru, wikidata_id, description, latitude, longitude,
                                      image_url, image_author, image_license, image_license_url, image_source_url)
                  VALUES (@n, @c, @ru, @qid, @desc, @lat, @lon, @img, @auth, @lic, @licurl, @isrc)
                  RETURNING id", ct, parameters))!;
        }

        if (existing == desired)
        {
            report.CitiesUnchanged++;
            return id.Value;
        }

        report.CitiesUpdated++;
        await Exec(c, tx,
            @"UPDATE cities SET name_ru = @ru, wikidata_id = @qid, description = @desc, latitude = @lat,
                     longitude = @lon, image_url = @img, image_author = @auth, image_license = @lic,
                     image_license_url = @licurl, image_source_url = @isrc
              WHERE id = @id", ct, parameters.Append(("id", id.Value)).ToArray());
        return id.Value;
    }

    private static decimal? Round(decimal? value) => value is { } v ? Math.Round(v, 6) : null;

    private static async Task UpsertRouteAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, int cityId, CatalogCity city, CatalogRoute route,
        DateTimeOffset dataCheckedAt, ImportReport report, TextWriter log, CancellationToken ct)
    {
        var themeId = await Scalar(c, tx, "SELECT id FROM themes WHERE slug = @s", ct, ("s", route.Theme)) as int?
            ?? throw new InvalidOperationException($"Theme '{route.Theme}' does not exist; apply migration 001 first.");

        var placeIds = new List<int>();
        foreach (var place in route.Places)
            placeIds.Add(await UpsertPlaceAsync(c, tx, cityId, city, place, dataCheckedAt, report, ct));

        var routeId = await UpsertRouteRowAsync(c, tx, cityId, themeId, route, report, ct);
        await SyncRoutePlacesAsync(c, tx, routeId, $"{city.Name}/{route.Slug}", placeIds, report, ct);
        await log.WriteLineAsync($"  {city.Name}/{route.Slug}: {route.Places.Count} places synchronised.");
    }

    private static async Task<int> UpsertRouteRowAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, int cityId, int themeId, CatalogRoute route,
        ImportReport report, CancellationToken ct)
    {
        int? routeId = null;
        RouteRow? existing = null;
        var pathDiffers = false;
        var pathJson = route.Path is { } p ? Json.Write(p.Coordinates) : null;

        await using (var cmd = Command(c, tx,
            @"SELECT id, theme_id, title, subtitle, description, image_url, duration_minutes, distance_meters,
                     image_author, image_license, image_license_url, image_source_url,
                     walking_path_source, walking_path_attribution,
                     walking_path IS DISTINCT FROM @wp::jsonb
              FROM routes WHERE city_id = @c AND slug = @s", ("c", cityId), ("s", route.Slug), ("wp", pathJson)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (await r.ReadAsync(ct))
            {
                routeId = r.GetInt32(0);
                existing = new RouteRow(r.GetInt32(1), r.GetString(2), Str(r, 3), r.GetString(4), Str(r, 5),
                    Int(r, 6), Int(r, 7), Str(r, 8), Str(r, 9), Str(r, 10), Str(r, 11), Str(r, 12), Str(r, 13));
                pathDiffers = pathJson is not null && !r.IsDBNull(14) && r.GetBoolean(14);
            }
        }

        var image = route.Image;
        var desired = new RouteRow(
            themeId, route.Title, route.Subtitle, route.Description,
            image?.Url ?? existing?.ImageUrl,
            route.DurationMinutes ?? existing?.DurationMinutes,
            route.DistanceMeters ?? existing?.DistanceMeters,
            image is null ? existing?.ImageAuthor : image.Author,
            image is null ? existing?.ImageLicense : image.License,
            image is null ? existing?.ImageLicenseUrl : image.LicenseUrl,
            image is null ? existing?.ImageSourceUrl : image.SourcePageUrl,
            route.Path is null ? existing?.PathSource : route.Path.Source,
            route.Path is null ? existing?.PathAttribution : route.Path.Attribution);

        var parameters = new (string, object?)[]
        {
            ("city", cityId), ("slug", route.Slug), ("theme", desired.ThemeId), ("title", desired.Title),
            ("sub", desired.Subtitle), ("desc", desired.Description), ("img", desired.ImageUrl),
            ("dur", desired.DurationMinutes), ("dist", desired.DistanceMeters), ("auth", desired.ImageAuthor),
            ("lic", desired.ImageLicense), ("licurl", desired.ImageLicenseUrl), ("src", desired.ImageSourceUrl),
            ("wp", pathJson), ("wpsrc", desired.PathSource), ("wpattr", desired.PathAttribution),
        };

        if (routeId is null)
        {
            report.RoutesInserted++;
            return (int)(await Scalar(c, tx,
                @"INSERT INTO routes (city_id, theme_id, slug, title, subtitle, description, image_url,
                                      duration_minutes, distance_meters, image_author, image_license,
                                      image_license_url, image_source_url, walking_path,
                                      walking_path_source, walking_path_attribution)
                  VALUES (@city, @theme, @slug, @title, @sub, @desc, @img, @dur, @dist, @auth, @lic, @licurl, @src,
                          @wp::jsonb, @wpsrc, @wpattr)
                  RETURNING id", ct, parameters))!;
        }

        if (existing == desired && !pathDiffers)
        {
            report.RoutesUnchanged++;
            return routeId.Value;
        }

        report.RoutesUpdated++;
        await Exec(c, tx,
            @"UPDATE routes SET theme_id = @theme, title = @title, subtitle = @sub, description = @desc,
                     image_url = @img, duration_minutes = @dur, distance_meters = @dist, image_author = @auth,
                     image_license = @lic, image_license_url = @licurl, image_source_url = @src,
                     walking_path = COALESCE(@wp::jsonb, walking_path), walking_path_source = @wpsrc,
                     walking_path_attribution = @wpattr
              WHERE id = @id", ct, parameters.Append(("id", routeId.Value)).ToArray());
        return routeId.Value;
    }

    private static async Task<int> UpsertPlaceAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, int cityId, CatalogCity city, CatalogPlace place,
        DateTimeOffset dataCheckedAt, ImportReport report, CancellationToken ct)
    {
        const string columns =
            @"id, city_id, name, description, address, latitude, longitude, image_url, image_alt, source_url,
              wikidata_id, image_author, image_license, image_license_url, image_source_url, data_checked_at";

        var (id, existingCity, existing) = await FindPlaceAsync(c, tx,
            $"SELECT {columns} FROM places WHERE wikidata_id = @q", ct, ("q", place.WikidataId));
        var adopted = false;

        if (id is null && place.Legacy is { } legacy)
        {
            (id, existingCity, existing) = await FindPlaceAsync(c, tx,
                $"SELECT {columns} FROM places WHERE city_id = @c AND name = @n AND address = @a AND wikidata_id IS NULL",
                ct, ("c", cityId), ("n", legacy.Name), ("a", legacy.Address));
            adopted = id is not null;
        }

        if (id is not null && existingCity != cityId)
            throw new InvalidOperationException(
                $"Place {place.WikidataId} already exists in a different city (city id {existingCity}).");

        var image = place.Image;
        var desired = new PlaceRow(
            place.Name, place.Description, place.Address,
            place.Latitude, place.Longitude,
            image?.Url ?? existing?.ImageUrl,
            image is null ? existing?.ImageAlt : place.Name,
            place.SourceUrl, place.WikidataId,
            image is null ? existing?.ImageAuthor : image.Author,
            image is null ? existing?.ImageLicense : image.License,
            image is null ? existing?.ImageLicenseUrl : image.LicenseUrl,
            image is null ? existing?.ImageSourceUrl : image.SourcePageUrl,
            dataCheckedAt);

        var parameters = new (string, object?)[]
        {
            ("city", cityId), ("name", desired.Name), ("desc", desired.Description), ("addr", desired.Address),
            ("lat", desired.Latitude), ("lon", desired.Longitude), ("img", desired.ImageUrl),
            ("alt", desired.ImageAlt), ("src", desired.SourceUrl), ("qid", desired.WikidataId),
            ("auth", desired.ImageAuthor), ("lic", desired.ImageLicense), ("licurl", desired.ImageLicenseUrl),
            ("isrc", desired.ImageSourceUrl), ("checked", desired.DataCheckedAt),
        };

        if (id is null)
        {
            report.PlacesInserted++;
            return (int)(await Scalar(c, tx,
                @"INSERT INTO places (city_id, name, description, address, latitude, longitude, image_url, image_alt,
                                      source_url, wikidata_id, image_author, image_license, image_license_url,
                                      image_source_url, data_checked_at)
                  VALUES (@city, @name, @desc, @addr, @lat, @lon, @img, @alt, @src, @qid, @auth, @lic, @licurl, @isrc,
                          @checked)
                  RETURNING id", ct, parameters))!;
        }

        if (existing == desired)
        {
            report.PlacesUnchanged++;
            return id.Value;
        }

        if (adopted) report.PlacesAdopted++; else report.PlacesUpdated++;
        await Exec(c, tx,
            @"UPDATE places SET name = @name, description = @desc, address = @addr, latitude = @lat,
                     longitude = @lon, image_url = @img, image_alt = @alt, source_url = @src,
                     wikidata_id = @qid, image_author = @auth, image_license = @lic,
                     image_license_url = @licurl, image_source_url = @isrc, data_checked_at = @checked
              WHERE id = @id", ct, parameters.Append(("id", id.Value)).ToArray());
        return id.Value;
    }

    /// <summary>
    /// The catalog's fetch time, the moment its data was read from Wikidata and Commons, at the microsecond
    /// precision of PostgreSQL (so that an unchanged import compares equal).
    /// </summary>
    public static DateTimeOffset DataCheckedAt(Catalog catalog)
    {
        var utc = catalog.FetchedAtUtc.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
    }

    private static async Task<(int? Id, int CityId, PlaceRow? Row)> FindPlaceAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, string sql, CancellationToken ct, params (string, object?)[] parameters)
    {
        await using var cmd = Command(c, tx, sql, parameters);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (null, 0, null);
        var row = new PlaceRow(
            r.GetString(2), r.GetString(3), r.GetString(4), Dec(r, 5), Dec(r, 6), Str(r, 7), Str(r, 8),
            Str(r, 9), Str(r, 10), Str(r, 11), Str(r, 12), Str(r, 13), Str(r, 14),
            r.IsDBNull(15) ? null : r.GetFieldValue<DateTimeOffset>(15));
        return (r.GetInt32(0), r.GetInt32(1), row);
    }

    /// <summary>
    /// Brings route_places to the desired order without DELETE. UNIQUE (route_id, visit_order) forbids
    /// swapping in place, so existing rows are first shifted by +10000 and then set to their final order.
    /// Existing links that are not part of the catalog are kept after the managed places.
    /// </summary>
    private static async Task SyncRoutePlacesAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, int routeId, string routeLabel, List<int> desiredIds,
        ImportReport report, CancellationToken ct)
    {
        var existing = new List<(int PlaceId, int Order)>();
        await using (var cmd = Command(c, tx,
            "SELECT place_id, visit_order FROM route_places WHERE route_id = @r ORDER BY visit_order", ("r", routeId)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct)) existing.Add((r.GetInt32(0), r.GetInt32(1)));
        }

        var extras = existing.Where(e => !desiredIds.Contains(e.PlaceId)).Select(e => e.PlaceId).ToList();
        foreach (var extra in extras) report.OrphanLinks.Add($"{routeLabel}: place id {extra}");

        var finalOrder = desiredIds.Concat(extras).ToList();
        var wanted = finalOrder.Select((placeId, index) => (PlaceId: placeId, Order: index + 1)).ToList();

        if (existing.OrderBy(e => e.PlaceId).SequenceEqual(wanted.OrderBy(w => w.PlaceId))) return;

        if (existing.Any(e => e.Order >= TemporaryOffset))
            throw new InvalidOperationException($"{routeLabel}: visit_order values above {TemporaryOffset} are not supported.");

        // Phase 1: move existing rows out of the way.
        if (existing.Count > 0)
            await Exec(c, tx, "UPDATE route_places SET visit_order = visit_order + @o WHERE route_id = @r", ct,
                ("o", TemporaryOffset), ("r", routeId));

        // Add missing links at temporary positions that cannot collide.
        var existingIds = existing.Select(e => e.PlaceId).ToHashSet();
        var index = 0;
        foreach (var placeId in desiredIds.Where(id => !existingIds.Contains(id)))
        {
            await Exec(c, tx,
                "INSERT INTO route_places (route_id, place_id, visit_order) VALUES (@r, @p, @o)", ct,
                ("r", routeId), ("p", placeId), ("o", NewRowOffset + ++index));
            report.RoutePlacesInserted++;
        }

        // Phase 2: set the final order.
        var previousOrder = existing.ToDictionary(e => e.PlaceId, e => e.Order);
        foreach (var (placeId, order) in wanted)
        {
            await Exec(c, tx, "UPDATE route_places SET visit_order = @o WHERE route_id = @r AND place_id = @p", ct,
                ("o", order), ("r", routeId), ("p", placeId));
            if (previousOrder.TryGetValue(placeId, out var before) && before != order) report.RoutePlacesReordered++;
        }
    }

    private static async Task ReportLegacyAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Dictionary<int, string> cityIds, ImportReport report, CancellationToken ct)
    {
        await using var cmd = Command(c, tx,
            "SELECT id, city_id, name, address FROM places WHERE wikidata_id IS NULL AND city_id = ANY(@ids) ORDER BY id",
            ("ids", cityIds.Keys.ToArray()));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            report.UnmatchedLegacyPlaces.Add(new LegacyPlace(r.GetInt32(0), cityIds[r.GetInt32(1)], r.GetString(2), r.GetString(3)));
    }

    private static NpgsqlCommand Command(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.Add(new NpgsqlParameter(name, value ?? DBNull.Value));
        return cmd;
    }

    private static async Task<object?> Scalar(
        NpgsqlConnection c, NpgsqlTransaction? tx, string sql, CancellationToken ct, params (string, object?)[] parameters)
    {
        await using var cmd = Command(c, tx, sql, parameters);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value is DBNull ? null : value;
    }

    private static async Task Exec(
        NpgsqlConnection c, NpgsqlTransaction tx, string sql, CancellationToken ct, params (string, object?)[] parameters)
    {
        await using var cmd = Command(c, tx, sql, parameters);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string? Str(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static int? Int(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
    private static decimal? Dec(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
}
