using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>
/// Shared fixture: one PostgreSQL 17 container with the repository SQL scripts and migrations applied and the
/// multi-city catalog (data/enriched/catalog.json) imported by the real importer, plus the WebApplicationFactory
/// variants used by the tests.
/// The real developer database is never used.
/// </summary>
public sealed class TestEnvironment : IAsyncLifetime
{
    public const string AllowedOrigin = "http://localhost:5173";
    public const string UnreachableConnectionString =
        "Host=127.0.0.1;Port=1;Database=themetrail;Username=x;Password=x;Timeout=1;Command Timeout=2;Pooling=false";

    // Applied in the documented order: base scripts first, then the versioned migrations.
    private static readonly string[] Scripts =
    [
        "schema.sql", "seed.sql", "integrity.sql",
        "access_control.sql", "views.sql", "procedures.sql",
        "migrations/001_multi_city_enrichment.sql", "migrations/002_importer_role.sql",
        "migrations/003_route_walking_path.sql", "migrations/005_city_profile.sql",
        "migrations/006_content_translations.sql", "migrations/007_place_data_checked.sql"
    ];

    public const int CityCount = 30;
    public const int RouteCount = 85;
    public Catalog Catalog { get; private set; } = null!;

    /// <summary>Places in the database: the catalog plus the legacy Vilnius wedding palace that has no Wikidata item.</summary>
    public int PlaceCount => Catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).Count() + 1;

    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("themetrail")
            .Build();

    public string AdminConnectionString => _container.GetConnectionString();
    public string AppConnectionString { get; private set; } = "";

    public ApiFactory Testing { get; private set; } = null!;
    public ApiFactory Development { get; private set; } = null!;
    public ApiFactory Unreachable { get; private set; } = null!;

    /// <summary>
    /// Runs the API on a real Kestrel server (random port) for behaviour that TestServer does not
    /// reproduce, such as Kestrel's MaxRequestBodySize.
    /// </summary>
    public ApiFactory Kestrel { get; private set; } = null!;


    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var scriptsDir = FindDatabaseDirectory();
        await using (var admin = new NpgsqlConnection(AdminConnectionString))
        {
            await admin.OpenAsync();
            foreach (var script in Scripts)
            {
                var sql = await File.ReadAllTextAsync(Path.Combine(scriptsDir, script));
                await using var cmd = new NpgsqlCommand(sql, admin);
                await cmd.ExecuteNonQueryAsync();
            }

            var password = Guid.NewGuid().ToString("N");
            var importerPassword = Guid.NewGuid().ToString("N");
            await using var alter = new NpgsqlCommand(
                $"ALTER ROLE themetrail_app PASSWORD '{password}'; ALTER ROLE themetrail_importer PASSWORD '{importerPassword}'", admin);
            await alter.ExecuteNonQueryAsync();

            // Multi-city data comes from the same importer that is used for the real database.
            var importerConnection = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            {
                Username = "themetrail_importer",
                Password = importerPassword,
                Pooling = false
            }.ConnectionString;
            var repoRoot = Path.GetDirectoryName(scriptsDir)!;
            Catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(Path.Combine(repoRoot, RepoPaths.CatalogRelative)));
            await new CatalogImporter().ImportAsync(
                importerConnection, Catalog, new ImportOptions(), TextWriter.Null, CancellationToken.None);

            var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            {
                Username = "themetrail_app",
                Password = password
            };
            AppConnectionString = builder.ConnectionString;
        }

        Testing = new ApiFactory("Testing", AppConnectionString);
        Development = new ApiFactory("Development", AppConnectionString);
        Unreachable = new ApiFactory("Testing", UnreachableConnectionString);

        Kestrel = new ApiFactory("Testing", AppConnectionString);
        Kestrel.UseKestrel(0);
        Kestrel.StartServer();
    }


    public async Task DisposeAsync()
    {
        if (Testing is not null) await Testing.DisposeAsync();
        if (Development is not null) await Development.DisposeAsync();
        if (Unreachable is not null) await Unreachable.DisposeAsync();
        if (Kestrel is not null) await Kestrel.DisposeAsync();
        await _container.DisposeAsync();
    }

    private static string FindDatabaseDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "database");
            if (File.Exists(Path.Combine(candidate, "schema.sql"))) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not find database/schema.sql above the test assembly.");
    }
}

public sealed class ApiFactory(string environment, string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:ThemeTrailDatabase", connectionString);
        builder.UseSetting("Cors:AllowedOrigins:0", TestEnvironment.AllowedOrigin);
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<TestEnvironment>
{
    public const string Name = "Database";
}
