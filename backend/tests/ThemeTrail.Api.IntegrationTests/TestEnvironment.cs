using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>
/// Shared fixture: one PostgreSQL 17 container with the repository SQL scripts applied,
/// plus the WebApplicationFactory variants used by the tests.
/// The real developer database is never used.
/// </summary>
public sealed class TestEnvironment : IAsyncLifetime
{
    public const string AllowedOrigin = "http://localhost:5173";
    public const string UnreachableConnectionString =
        "Host=127.0.0.1;Port=1;Database=themetrail;Username=x;Password=x;Timeout=1;Command Timeout=2;Pooling=false";

    // Applied in the documented order.
    private static readonly string[] Scripts =
    [
        "schema.sql", "seed.sql", "integrity.sql",
        "access_control.sql", "views.sql", "procedures.sql"
    ];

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
            await using var alter = new NpgsqlCommand(
                $"ALTER ROLE themetrail_app PASSWORD '{password}'", admin);
            await alter.ExecuteNonQueryAsync();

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
