using Npgsql;
using Testcontainers.PostgreSql;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Tests;

/// <summary>
/// One disposable PostgreSQL 17 container: schema + seed + migrations (applied twice to prove idempotency),
/// the SQL test scripts of the migrations, then the first import of data/enriched/catalog.json.
/// The author's local database is never touched.
/// </summary>
public sealed class ImporterDatabase : IAsyncLifetime
{
    private static readonly string[] BaseScripts =
        ["schema.sql", "seed.sql", "integrity.sql", "access_control.sql", "views.sql", "procedures.sql"];

    private static readonly string[] Migrations =
        ["migrations/001_multi_city_enrichment.sql", "migrations/002_importer_role.sql", "migrations/003_route_walking_path.sql",
         "migrations/005_city_profile.sql", "migrations/006_content_translations.sql",
         "migrations/007_place_data_checked.sql"];

    private static readonly string[] MigrationTests =
        [
            "migrations/001_multi_city_enrichment_tests.sql", "migrations/002_importer_role_tests.sql",
            "migrations/003_route_walking_path_tests.sql", "migrations/005_city_profile_tests.sql",
            "migrations/006_content_translations_tests.sql", "migrations/007_place_data_checked_tests.sql",
        ];

    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("themetrail").Build();

    public string AdminConnectionString => _container.GetConnectionString();
    public string ImporterConnectionString { get; private set; } = "";
    public string AppConnectionString { get; private set; } = "";
    public Catalog Catalog { get; private set; } = null!;
    public ImportReport FirstReport { get; private set; } = null!;
    public List<string> Notices { get; } = [];

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var database = Path.Combine(RepoPaths.FindRepoRoot(AppContext.BaseDirectory), "database");

        await using (var admin = new NpgsqlConnection(AdminConnectionString))
        {
            admin.Notice += (_, e) => Notices.Add(e.Notice.MessageText);
            await admin.OpenAsync();

            foreach (var script in BaseScripts.Concat(Migrations).Concat(Migrations).Concat(MigrationTests))
                await Execute(admin, await File.ReadAllTextAsync(Path.Combine(database, script)));

            var importerPassword = Guid.NewGuid().ToString("N");
            var appPassword = Guid.NewGuid().ToString("N");
            await Execute(admin, $"ALTER ROLE themetrail_importer PASSWORD '{importerPassword}'");
            await Execute(admin, $"ALTER ROLE themetrail_app PASSWORD '{appPassword}'");
            ImporterConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            { Username = "themetrail_importer", Password = importerPassword, Pooling = false }.ConnectionString;
            AppConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            { Username = "themetrail_app", Password = appPassword, Pooling = false }.ConnectionString;
        }

        Catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(Path.Combine(RepoPaths.FindRepoRoot(AppContext.BaseDirectory), RepoPaths.CatalogRelative)));
        FirstReport = await Import(Catalog);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public Task<ImportReport> Import(Catalog catalog, ImportOptions? options = null) =>
        new CatalogImporter().ImportAsync(ImporterConnectionString, catalog, options ?? new ImportOptions(), TextWriter.Null, CancellationToken.None);

    public async Task<long> Count(string sql, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? AdminConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    public async Task<string?> Text(string sql)
    {
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (await cmd.ExecuteScalarAsync()) as string;
    }

    public async Task Run(string sql, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? AdminConnectionString);
        await connection.OpenAsync();
        await Execute(connection, sql);
    }

    private static async Task Execute(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ImporterDatabaseCollection : ICollectionFixture<ImporterDatabase>
{
    public const string Name = "ImporterDatabase";
}

[Collection(ImporterDatabaseCollection.Name)]
public class ImporterDatabaseTests(ImporterDatabase db)
{
    private int PlaceCount => db.Catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).Count();
    private int RouteCount => db.Catalog.Cities.Sum(c => c.Routes.Count);
    private int CityCount => db.Catalog.Cities.Count;

    private async Task<string> RouteOrder(string city, string slug) =>
        await db.Text(
            @"SELECT string_agg(COALESCE(p.wikidata_id, p.name), ',' ORDER BY rp.visit_order)
              FROM route_places rp JOIN routes r ON r.id = rp.route_id JOIN cities c ON c.id = r.city_id
              JOIN places p ON p.id = rp.place_id
              WHERE c.name = '" + city + "' AND r.slug = '" + slug + "'") ?? "";

    [Fact]
    public void MigrationSqlTests_PassedInTheFixture()
    {
        Assert.Contains(db.Notices, n => n.Contains("All 11 migration 001 tests passed"));
        Assert.Contains(db.Notices, n => n.Contains("All 6 importer role tests passed"));
        Assert.Contains(db.Notices, n => n.Contains("All 8 walking path tests passed"));
        Assert.Contains(db.Notices, n => n.Contains("All 8 city profile tests passed"));
        Assert.Contains(db.Notices, n => n.Contains("PASS: Test 4 - Impossible date rejected"));
    }

    [Fact]
    public async Task FirstImport_StoresTheRealFetchTimeAsTheDataCheckedDate_AndLeavesUnmanagedPlacesEmpty()
    {
        var fetched = CatalogImporter.DataCheckedAt(db.Catalog).ToString("yyyy-MM-dd HH:mm:ss.ffffff");
        Assert.Equal(PlaceCount, await db.Count(
            $"SELECT COUNT(*) FROM places WHERE data_checked_at = TIMESTAMPTZ '{fetched}+00'"));
        Assert.Equal(0, await db.Count(
            "SELECT COUNT(*) FROM places WHERE wikidata_id IS NULL AND data_checked_at IS NOT NULL"));
    }

    [Fact]
    public async Task FirstImport_StoresTheCityProfileOfEveryCity()
    {
        Assert.Equal(db.Catalog.Cities.Count, await db.Count(
            @"SELECT COUNT(*) FROM cities WHERE wikidata_id IS NOT NULL AND name_ru IS NOT NULL
                AND description IS NOT NULL AND latitude IS NOT NULL AND longitude IS NOT NULL
                AND image_url LIKE 'https://%' AND image_license IS NOT NULL AND image_source_url IS NOT NULL"));
        var vilnius = db.Catalog.Cities.Single(c => c.Name == "Vilnius");
        Assert.Equal(1, await db.Count(
            $"SELECT COUNT(*) FROM cities WHERE name = 'Vilnius' AND wikidata_id = '{vilnius.WikidataId}'"));
    }

    [Fact]
    public async Task Import_CityWithoutPhotoOrDescription_KeepsTheStoredProfile()
    {
        var original = db.Catalog;
        var stripped = original with
        {
            Cities = original.Cities.Select((c, i) => i == 0 ? c with { Image = null, Description = null } : c).ToList(),
        };
        Assert.Equal(0, (await db.Import(stripped)).TotalChanges);
        Assert.Equal(original.Cities.Count, await db.Count("SELECT COUNT(*) FROM cities WHERE image_url IS NOT NULL AND description IS NOT NULL"));
    }

    [Fact]
    public async Task Import_ChangedCityDescription_UpdatesOnlyThatCity()
    {
        var original = db.Catalog;
        var changed = original with
        {
            Cities = original.Cities.Select((c, i) => i == 1 ? c with { Description = c.Description + " Изменено." } : c).ToList(),
        };
        try
        {
            var report = await db.Import(changed);
            Assert.Equal(1, report.CitiesUpdated);
            Assert.Equal(original.Cities.Count - 1, report.CitiesUnchanged);
            Assert.Equal(1, await db.Count("SELECT COUNT(*) FROM cities WHERE description LIKE '% Изменено.'"));
        }
        finally
        {
            Assert.Equal(1, (await db.Import(original)).CitiesUpdated);
        }
    }

    [Fact]
    public void FirstImport_ReportsExpectedChanges()
    {
        var r = db.FirstReport;
        var routes = db.Catalog.Cities.Sum(c => c.Routes.Count);
        Assert.Equal(db.Catalog.Cities.Count - 1, r.CitiesInserted); // Vilnius exists in the seed
        Assert.Equal(1, r.CitiesUpdated);                            // and receives its profile
        Assert.Equal(3, r.RoutesUpdated);          // the three legacy Vilnius routes are adopted by slug
        Assert.Equal(routes - 3, r.RoutesInserted);
        Assert.Equal(11, r.PlacesAdopted);         // legacy Vilnius places matched through the explicit pointer
        Assert.Equal(PlaceCount - 11, r.PlacesInserted);
        Assert.Equal(PlaceCount - 11, r.RoutePlacesInserted);
    }

    [Fact]
    public async Task FirstImport_ProducesTheExpectedCatalogInTheDatabase()
    {
        Assert.Equal(CityCount, await db.Count("SELECT COUNT(*) FROM cities"));
        Assert.Equal(RouteCount, await db.Count("SELECT COUNT(*) FROM routes"));
        Assert.Equal(PlaceCount + 1, await db.Count("SELECT COUNT(*) FROM places"));          // + the legacy wedding palace
        Assert.Equal(PlaceCount + 1, await db.Count("SELECT COUNT(*) FROM route_places"));
        Assert.Equal(PlaceCount, await db.Count("SELECT COUNT(DISTINCT wikidata_id) FROM places"));
        Assert.Equal(PlaceCount, await db.Count(
            @"SELECT COUNT(*) FROM places WHERE wikidata_id IS NOT NULL AND latitude IS NOT NULL AND longitude IS NOT NULL
              AND image_url LIKE 'https://%.wikimedia.org/%' AND image_url NOT LIKE '%utm_%' AND image_license IS NOT NULL
              AND image_source_url LIKE 'https://commons.wikimedia.org/%' AND source_url LIKE 'https://%'"));
        Assert.Equal(RouteCount, await db.Count(
            @"SELECT COUNT(*) FROM routes WHERE image_license IS NOT NULL AND image_source_url IS NOT NULL
              AND distance_meters > 0 AND duration_minutes > 0"));
        Assert.Equal(0, await db.Count(
            "SELECT COUNT(*) FROM route_places rp JOIN routes r ON r.id = rp.route_id JOIN places p ON p.id = rp.place_id WHERE r.city_id <> p.city_id"));
    }

    [Fact]
    public async Task FirstImport_StoresTheWalkingPathOfEveryRoute()
    {
        Assert.Equal(RouteCount, await db.Count(
            @"SELECT COUNT(*) FROM routes WHERE jsonb_typeof(walking_path) = 'array' AND jsonb_array_length(walking_path) >= 2
              AND walking_path_source = 'osrm-foot' AND walking_path_attribution LIKE '%OpenStreetMap%'"));

        var route = db.Catalog.Cities[0].Routes[0];
        var first = route.Path!.Coordinates[0];
        Assert.Equal(route.Path.Coordinates.Count, await db.Count(
            "SELECT jsonb_array_length(walking_path) FROM routes WHERE city_id = 1 AND slug = 'history'"));
        Assert.Equal(first[0], double.Parse(
            (await db.Text("SELECT (walking_path -> 0 ->> 0) FROM routes WHERE city_id = 1 AND slug = 'history'"))!,
            System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(route.DistanceMeters, (int)await db.Count("SELECT distance_meters FROM routes WHERE city_id = 1 AND slug = 'history'"));
        Assert.Equal(route.DurationMinutes, (int)await db.Count("SELECT duration_minutes FROM routes WHERE city_id = 1 AND slug = 'history'"));
    }

    [Fact]
    public async Task Import_UpdatesAChangedPath_KeepsAMissingOne_AndIsIdempotent()
    {
        var original = db.Catalog;
        var route = original.Cities[2].Routes[1];
        var coordinates = route.Path!.Coordinates.Select(c => c.ToArray()).ToList();
        coordinates[1] = [coordinates[1][0] + 0.0001, coordinates[1][1]];
        Catalog With(Func<CatalogRoute, CatalogRoute> change) => original with
        {
            Cities = original.Cities.Select(c => c.WikidataId != original.Cities[2].WikidataId ? c : c with
            { Routes = c.Routes.Select(r => r.Slug == route.Slug ? change(r) : r).ToList() }).ToList(),
        };

        var changed = With(r => r with { Path = r.Path! with { Coordinates = coordinates } });
        Assert.Equal(1, (await db.Import(changed, new ImportOptions { DryRun = true })).RoutesUpdated);
        Assert.Equal(1, (await db.Import(changed)).RoutesUpdated);
        Assert.Equal(0, (await db.Import(changed)).TotalChanges);

        // A catalog without a path never wipes the stored one.
        var withoutPath = With(r => r with { Path = null });
        Assert.Equal(0, (await db.Import(withoutPath)).TotalChanges);
        Assert.Equal(coordinates.Count, await db.Count(
            $@"SELECT jsonb_array_length(r.walking_path) FROM routes r JOIN cities c ON c.id = r.city_id
              WHERE c.name = '{original.Cities[2].Name}' AND r.slug = '{route.Slug}'"));

        Assert.Equal(1, (await db.Import(original)).RoutesUpdated);   // restore
        Assert.Equal(0, (await db.Import(original)).TotalChanges);
    }

    [Fact]
    public async Task WalkingPath_IsWritableByTheImporterOnly_AndConstrained()
    {
        var app = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Run("UPDATE routes SET walking_path = NULL", db.AppConnectionString));
        Assert.Equal("42501", app.SqlState);

        var bad = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Run("UPDATE routes SET walking_path = '{}'::jsonb WHERE id = 1", db.ImporterConnectionString));
        Assert.Equal("23514", bad.SqlState);

        Assert.Equal(RouteCount, await db.Count("SELECT COUNT(*) FROM v_route_catalog", db.AppConnectionString));
    }

    [Fact]
    public async Task LegacyRows_AreKeptAndAdopted_AndUnmatchedOnesAreReported()
    {
        var legacy = Assert.Single(db.FirstReport.UnmatchedLegacyPlaces);
        Assert.Equal("Дворец бракосочетаний", legacy.Name);
        Assert.Equal("Vilnius", legacy.CityName);
        Assert.Equal(1, await db.Count("SELECT COUNT(*) FROM places WHERE wikidata_id IS NULL"));

        // Adopted legacy rows keep their identity (ids 1..12 of the seed).
        Assert.Equal(1, await db.Count("SELECT id FROM places WHERE wikidata_id = 'Q1281237'"));
        Assert.Equal("1,2,3", await db.Text("SELECT string_agg(id::text, ',' ORDER BY id) FROM routes WHERE city_id = 1"));

        // The unmatched palace stays linked, after the managed places of its route.
        var order = await RouteOrder("Vilnius", "architecture");
        Assert.EndsWith(",Дворец бракосочетаний", order);
        Assert.StartsWith("Q3331436,Q12118147,Q2029084,Q18405651,Q7931195", order);
        Assert.Contains(db.FirstReport.OrphanLinks, o => o.StartsWith("Vilnius/architecture"));
    }

    [Fact]
    public async Task SecondImport_ChangesNothing()
    {
        var before = await db.Count("SELECT COUNT(*) FROM places") * 1000 + await db.Count("SELECT COUNT(*) FROM route_places");
        var report = await db.Import(db.Catalog);

        Assert.Equal(0, report.TotalChanges);
        Assert.Equal(RouteCount, report.RoutesUnchanged);
        Assert.Equal(PlaceCount, report.PlacesUnchanged);
        Assert.Single(report.UnmatchedLegacyPlaces);
        Assert.Equal(before, await db.Count("SELECT COUNT(*) FROM places") * 1000 + await db.Count("SELECT COUNT(*) FROM route_places"));
    }

    [Fact]
    public async Task Import_RestoresVisitOrder_WithTheTwoPhaseReorder()
    {
        var expected = await RouteOrder("Prague", "history");
        // Reverse the order directly in the database (admin), keeping the unique constraint satisfied.
        await db.Run(
            @"UPDATE route_places SET visit_order = visit_order + 1000
              WHERE route_id = (SELECT r.id FROM routes r JOIN cities c ON c.id = r.city_id WHERE c.name = 'Prague' AND r.slug = 'history');
              UPDATE route_places SET visit_order = 3006 - (visit_order - 1000)
              WHERE route_id = (SELECT r.id FROM routes r JOIN cities c ON c.id = r.city_id WHERE c.name = 'Prague' AND r.slug = 'history');
              UPDATE route_places SET visit_order = visit_order - 3000
              WHERE route_id = (SELECT r.id FROM routes r JOIN cities c ON c.id = r.city_id WHERE c.name = 'Prague' AND r.slug = 'history');");
        Assert.NotEqual(expected, await RouteOrder("Prague", "history"));

        var report = await db.Import(db.Catalog);

        Assert.Equal(expected, await RouteOrder("Prague", "history"));
        Assert.True(report.RoutePlacesReordered >= 4);
        Assert.Equal(0, (await db.Import(db.Catalog)).TotalChanges);
    }

    [Fact]
    public async Task Import_UpdatesChangedContent_AndDryRunRollsBack()
    {
        var original = db.Catalog;
        var city = original.Cities[1];
        var route = city.Routes[0];
        var changedPlace = route.Places[0] with { Description = "Изменённое описание для проверки" };
        var changed = original with
        {
            Cities = original.Cities.Select(c => c.WikidataId != city.WikidataId ? c : c with
            {
                Routes = c.Routes.Select(r => r.Slug != route.Slug ? r : r with
                { Places = r.Places.Select(p => p.WikidataId == changedPlace.WikidataId ? changedPlace : p).ToList() }).ToList(),
            }).ToList(),
        };

        var dry = await db.Import(changed, new ImportOptions { DryRun = true });
        Assert.Equal(1, dry.PlacesUpdated);
        Assert.NotEqual(changedPlace.Description,
            await db.Text($"SELECT description FROM places WHERE wikidata_id = '{changedPlace.WikidataId}'"));

        var applied = await db.Import(changed);
        Assert.Equal(1, applied.PlacesUpdated);
        Assert.Equal(changedPlace.Description,
            await db.Text($"SELECT description FROM places WHERE wikidata_id = '{changedPlace.WikidataId}'"));

        Assert.Equal(1, (await db.Import(original)).PlacesUpdated);   // restore
        Assert.Equal(0, (await db.Import(original)).TotalChanges);
    }

    [Fact]
    public async Task Import_RefusesRolesOtherThanTheImporter_UnlessAllowed()
    {
        var importer = new CatalogImporter();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            importer.ImportAsync(db.AdminConnectionString, db.Catalog, new ImportOptions(), TextWriter.Null, CancellationToken.None));

        var report = await importer.ImportAsync(
            db.AdminConnectionString, db.Catalog, new ImportOptions { AllowAnyRole = true, DryRun = true }, TextWriter.Null, CancellationToken.None);
        Assert.Equal(0, report.TotalChanges);
    }

    [Fact]
    public async Task Import_FailsAtomically_WhenAThemeIsMissing()
    {
        var route = db.Catalog.Cities[0].Routes[0] with { Theme = "no-such-theme" };
        var broken = db.Catalog with
        {
            Cities = [new CatalogCity("Atomic City", "Атомный", "XX", "Q1", null, null, [route])],
        };
        var before = await db.Count("SELECT COUNT(*) FROM cities");

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Import(broken));

        Assert.Equal(before, await db.Count("SELECT COUNT(*) FROM cities"));   // the city insert was rolled back
    }

    [Fact]
    public async Task ImporterRole_CannotDelete_NorChangeSchema()
    {
        var delete = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Run("DELETE FROM route_places WHERE false", db.ImporterConnectionString));
        Assert.Equal("42501", delete.SqlState);

        var ddl = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Run("CREATE TABLE public.nope (id int)", db.ImporterConnectionString));
        Assert.Equal("42501", ddl.SqlState);

        var themes = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Run("UPDATE themes SET name = 'x'", db.ImporterConnectionString));
        Assert.Equal("42501", themes.SqlState);
    }

    [Theory]
    [InlineData("INSERT INTO cities (name, country_code) VALUES ('Hacked', 'XX')")]
    [InlineData("UPDATE places SET name = 'Hacked'")]
    [InlineData("UPDATE routes SET title = 'Hacked'")]
    [InlineData("DELETE FROM route_places")]
    public async Task ApiRole_StillCannotWrite(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Run(sql, db.AppConnectionString));
        Assert.Equal("42501", ex.SqlState);
    }

    [Fact]
    public async Task ApiRole_CanReadTheExtendedViews()
    {
        Assert.Equal(RouteCount, await db.Count("SELECT COUNT(*) FROM v_route_catalog", db.AppConnectionString));
        Assert.Equal(PlaceCount + 1, await db.Count("SELECT COUNT(*) FROM v_route_details", db.AppConnectionString));
        Assert.Equal(PlaceCount, await db.Count(
            "SELECT COUNT(*) FROM v_route_details WHERE wikidata_id IS NOT NULL AND image_license IS NOT NULL", db.AppConnectionString));
    }

    [Fact]
    public async Task CityIntegrityTrigger_StillRejectsCrossCityLinks()
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Run(
            @"INSERT INTO route_places (route_id, place_id, visit_order)
              SELECT (SELECT id FROM routes WHERE city_id = 1 LIMIT 1),
                     (SELECT id FROM places WHERE city_id <> 1 LIMIT 1), 99"));
        Assert.Equal("23514", ex.SqlState);
    }
}
