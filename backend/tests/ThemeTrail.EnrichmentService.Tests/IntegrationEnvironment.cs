using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.EnrichmentService.Messaging;
using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Tests;

/// <summary>
/// One PostgreSQL 17 and one RabbitMQ container with the repository SQL applied. The real developer database
/// and the running project containers are never used.
/// </summary>
public sealed class IntegrationEnvironment : IAsyncLifetime
{
    public const string RabbitUser = "themetrail";
    public const string RabbitPassword = "test-only";
    public const string EventsTestQueue = "test.catalog-updated";

    private static readonly string[] Scripts =
    [
        "schema.sql", "seed.sql", "integrity.sql", "access_control.sql", "views.sql", "procedures.sql",
        "migrations/001_multi_city_enrichment.sql", "migrations/002_importer_role.sql",
        "migrations/003_route_walking_path.sql", "migrations/004_processed_message.sql", "migrations/005_city_profile.sql",
        "migrations/006_content_translations.sql", "migrations/007_place_data_checked.sql",
    ];

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("themetrail").Build();
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-alpine").WithUsername(RabbitUser).WithPassword(RabbitPassword).Build();
    private IConnection? _connection;

    public string AdminConnectionString => _postgres.GetConnectionString();
    public string ImporterConnectionString { get; private set; } = "";
    public string RabbitHost => _rabbit.Hostname;
    public int RabbitPort => _rabbit.GetMappedPublicPort(5672);
    public int CityId { get; private set; }
    public IChannel Channel { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbit.StartAsync());

        var scriptsDir = FindDatabaseDirectory();
        await using (var admin = new NpgsqlConnection(AdminConnectionString))
        {
            await admin.OpenAsync();
            foreach (var script in Scripts)
                await Execute(admin, await File.ReadAllTextAsync(Path.Combine(scriptsDir, script)));

            // The SQL tests of the migration run as part of the fixture (they raise on failure).
            await Execute(admin, await File.ReadAllTextAsync(Path.Combine(scriptsDir, "migrations/004_processed_message_tests.sql")));

            var password = Guid.NewGuid().ToString("N");
            await Execute(admin, $"ALTER ROLE themetrail_importer PASSWORD '{password}'");
            ImporterConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            {
                Username = "themetrail_importer",
                Password = password,
            }.ConnectionString;

            await using var find = new NpgsqlCommand(
                "INSERT INTO cities (name, country_code) SELECT @n, @c WHERE NOT EXISTS (SELECT 1 FROM cities WHERE name = @n AND country_code = @c)", admin);
            find.Parameters.AddWithValue("n", TestData.CityName);
            find.Parameters.AddWithValue("c", TestData.CountryCode);
            await find.ExecuteNonQueryAsync();
            await using var id = new NpgsqlCommand("SELECT id FROM cities WHERE name = @n AND country_code = @c", admin);
            id.Parameters.AddWithValue("n", TestData.CityName);
            id.Parameters.AddWithValue("c", TestData.CountryCode);
            CityId = (int)(await id.ExecuteScalarAsync())!;
        }

        _connection = await new ConnectionFactory
        {
            HostName = RabbitHost,
            Port = RabbitPort,
            UserName = RabbitUser,
            Password = RabbitPassword,
        }.CreateConnectionAsync();
        Channel = await _connection.CreateChannelAsync();
        await RabbitMqConnection.DeclareTopologyAsync(Channel, CancellationToken.None);
        await Channel.QueueDeclareAsync(EventsTestQueue, durable: true, exclusive: false, autoDelete: false);
        await Channel.QueueBindAsync(EventsTestQueue, MessagingTopology.EventsExchange, MessagingTopology.CatalogUpdatedRoutingKey);
    }

    public async Task DisposeAsync()
    {
        if (_connection is not null) await _connection.CloseAsync();
        await _rabbit.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public async Task PurgeAsync()
    {
        foreach (var queue in new[]
        {
            MessagingTopology.CatalogRefreshQueue, MessagingTopology.CatalogRefreshDeadLetterQueue, EventsTestQueue,
        })
        {
            await Channel.QueuePurgeAsync(queue);
        }
    }

    public async Task PublishCommandAsync(
        byte[] body, Guid messageId, IDictionary<string, object?>? headers = null)
    {
        var properties = new BasicProperties
        {
            MessageId = messageId.ToString(),
            ContentType = MessagingTopology.JsonContentType,
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers,
        };
        await Channel.BasicPublishAsync(
            MessagingTopology.CommandsExchange, MessagingTopology.CatalogRefreshRequestedRoutingKey,
            mandatory: true, properties, body);
    }

    public Task PublishCommandAsync(Guid messageId, int? cityId = null, IDictionary<string, object?>? headers = null) =>
        PublishCommandAsync(
            MessageParser.Serialize(new CatalogRefreshRequested(messageId, cityId ?? CityId, DateTimeOffset.UtcNow)),
            messageId, headers);

    public async Task<BasicGetResult> WaitForMessageAsync(string queue, TimeSpan? timeout = null)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < (timeout ?? TimeSpan.FromSeconds(60)))
        {
            var result = await Channel.BasicGetAsync(queue, autoAck: true);
            if (result is not null) return result;
            await Task.Delay(100);
        }
        throw new TimeoutException($"No message arrived in '{queue}'.");
    }

    public async Task<long> CountProcessedAsync(Guid messageId)
    {
        await using var admin = new NpgsqlConnection(AdminConnectionString);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM processed_message WHERE message_id = @id", admin);
        cmd.Parameters.AddWithValue("id", messageId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task<long> CountPlacesAsync(params string[] wikidataIds)
    {
        await using var admin = new NpgsqlConnection(AdminConnectionString);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM places WHERE wikidata_id = ANY(@ids)", admin);
        cmd.Parameters.AddWithValue("ids", wikidataIds);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task MarkProcessedAsync(Guid messageId)
    {
        await using var admin = new NpgsqlConnection(AdminConnectionString);
        await admin.OpenAsync();
        await Execute(admin, $"INSERT INTO processed_message (message_id) VALUES ('{messageId}')");
    }

    public EnrichmentFactory CreateFactory(ICatalogSource source, string? importerConnection = null, bool otlp = false) =>
        new(this, source, importerConnection ?? ImporterConnectionString, otlp);

    public static string RoutesFile() =>
        Path.Combine(RepoPaths.FindRepoRoot(AppContext.BaseDirectory), RepoPaths.RoutesRelative);

    private static async Task Execute(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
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

/// <summary>The whole service host (consumer, health endpoints) against the test containers and a faked external source.</summary>
public sealed class EnrichmentFactory(
    IntegrationEnvironment environment, ICatalogSource source, string importerConnection, bool otlp)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("RabbitMq:Host", environment.RabbitHost);
        builder.UseSetting("RabbitMq:Port", environment.RabbitPort.ToString());
        builder.UseSetting("RabbitMq:UserName", IntegrationEnvironment.RabbitUser);
        builder.UseSetting("RabbitMq:Password", IntegrationEnvironment.RabbitPassword);
        builder.UseSetting("ConnectionStrings:Importer", importerConnection);
        builder.UseSetting("Enrichment:RoutesFile", IntegrationEnvironment.RoutesFile());
        builder.UseSetting("Enrichment:MaxAttempts", "3");
        builder.UseSetting("Enrichment:RetryBackoff", "00:00:00.050");
        if (otlp) builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1");
        builder.ConfigureServices(services => services.AddSingleton(source));
    }
}

/// <summary>Replaces the Wikidata/Commons/OSRM calls: returns a scripted catalog or throws a scripted failure.</summary>
public sealed class ScriptedCatalogSource(Func<int, Catalog> behaviour) : ICatalogSource
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public Task<Catalog> BuildAsync(CityDefinition city, CancellationToken ct) =>
        Task.FromResult(behaviour(Interlocked.Increment(ref _calls)));
}

[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<IntegrationEnvironment>
{
    public const string Name = "Enrichment integration";
}

public static class Ids
{
    private static int _next = Random.Shared.Next(100_000, 800_000);

    public static string Qid() => "Q" + Interlocked.Increment(ref _next);

    public static string Text(object? value) => value switch
    {
        byte[] bytes => Encoding.UTF8.GetString(bytes),
        _ => value?.ToString() ?? "",
    };
}
