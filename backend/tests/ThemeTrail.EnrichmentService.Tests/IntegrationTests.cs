using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.EnrichmentService.Messaging;

namespace ThemeTrail.EnrichmentService.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class CatalogRefreshIntegrationTests(IntegrationEnvironment env) : IAsyncLifetime
{
    private EnrichmentFactory? _factory;

    public Task InitializeAsync() => env.PurgeAsync();

    public async Task DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
    }

    private void Start(ScriptedCatalogSource source, string? importerConnection = null, bool otlp = false)
    {
        _factory = env.CreateFactory(source, importerConnection, otlp);
        _factory.CreateClient(); // starts the host and with it the consumer
    }

    private static CatalogUpdated ReadEvent(BasicGetResult result) =>
        JsonSerializer.Deserialize<CatalogUpdated>(result.Body.Span, MessageParser.JsonOptions)!;

    private static Catalog NewCatalog() => TestData.ValidCatalog(Ids.Qid(), Ids.Qid(), Ids.Qid());

    [Fact]
    public async Task A_command_is_imported_and_catalog_updated_is_published_with_propagated_context()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Telemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);

        var catalog = NewCatalog();
        var qids = catalog.Cities[0].Routes[0].Places.Select(p => p.WikidataId).ToArray();
        var source = new ScriptedCatalogSource(_ => catalog);
        Start(source);

        var messageId = Guid.NewGuid();
        const string traceId = "0af7651916cd43dd8448eb211c80319c";
        await env.PublishCommandAsync(messageId, headers: new Dictionary<string, object?>
        {
            [MessagingTopology.CorrelationIdHeader] = "corr-happy",
            [MessagingTopology.TraceParentHeader] = $"00-{traceId}-b7ad6b7169203331-01",
        });

        var delivery = await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue);
        var updated = ReadEvent(delivery);

        Assert.Equal(messageId, updated.CausationId);
        Assert.Equal(env.CityId, updated.CityId);
        Assert.Equal(1, updated.RoutesChanged);
        Assert.Equal(3, updated.PlacesChanged);
        Assert.Equal(1, await env.CountProcessedAsync(messageId));
        Assert.Equal(3, await env.CountPlacesAsync(qids));

        Assert.Equal(DeliveryModes.Persistent, delivery.BasicProperties.DeliveryMode);
        Assert.Equal(MessagingTopology.JsonContentType, delivery.BasicProperties.ContentType);
        Assert.Equal("corr-happy", Ids.Text(delivery.BasicProperties.Headers![MessagingTopology.CorrelationIdHeader]));
        Assert.Contains(traceId, Ids.Text(delivery.BasicProperties.Headers![MessagingTopology.TraceParentHeader]));
        Assert.Equal(1, source.Calls);
    }

    [Fact]
    public async Task A_duplicate_message_id_is_re_announced_without_a_second_import()
    {
        var source = new ScriptedCatalogSource(_ => NewCatalog());
        Start(source);

        var duplicate = Guid.NewGuid();
        await env.PublishCommandAsync(duplicate);
        await env.PublishCommandAsync(duplicate);
        var sentinel = Guid.NewGuid();
        await env.PublishCommandAsync(sentinel);

        // Messages are handled in order (prefetch 1): the original, the duplicate, then the sentinel.
        var first = ReadEvent(await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue));
        var again = ReadEvent(await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue));
        var last = ReadEvent(await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue));

        Assert.Equal(duplicate, first.CausationId);
        Assert.Equal(3, first.PlacesChanged);
        Assert.Equal(duplicate, again.CausationId);
        Assert.NotEqual(first.MessageId, again.MessageId);
        Assert.Equal(0, again.RoutesChanged);
        Assert.Equal(0, again.PlacesChanged);
        Assert.Equal(sentinel, last.CausationId);
        Assert.Equal(2, source.Calls); // the duplicate did not fetch or import again
        Assert.Equal(1, await env.CountProcessedAsync(duplicate));
        Assert.Null(await env.Channel.BasicGetAsync(IntegrationEnvironment.EventsTestQueue, autoAck: true));
        Assert.Null(await env.Channel.BasicGetAsync(MessagingTopology.CatalogRefreshDeadLetterQueue, autoAck: true));
    }

    [Fact]
    public async Task An_already_recorded_message_id_is_only_re_announced()
    {
        var source = new ScriptedCatalogSource(_ => NewCatalog());
        Start(source);

        var recorded = Guid.NewGuid();
        await env.MarkProcessedAsync(recorded);
        await env.PublishCommandAsync(recorded);
        var sentinel = Guid.NewGuid();
        await env.PublishCommandAsync(sentinel);

        var announced = ReadEvent(await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue));
        Assert.Equal(recorded, announced.CausationId);
        Assert.Equal(0, announced.PlacesChanged);
        Assert.Equal(sentinel, ReadEvent(await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue)).CausationId);
        Assert.Equal(1, source.Calls);
    }

    [Fact]
    public async Task Poison_messages_go_straight_to_the_dead_letter_queue()
    {
        var source = new ScriptedCatalogSource(_ => NewCatalog());
        Start(source);

        await env.PublishCommandAsync(Encoding.UTF8.GetBytes("{ definitely not json"), Guid.NewGuid());
        await env.PublishCommandAsync(Guid.NewGuid(), cityId: 987_654);

        var first = await env.WaitForMessageAsync(MessagingTopology.CatalogRefreshDeadLetterQueue);
        var second = await env.WaitForMessageAsync(MessagingTopology.CatalogRefreshDeadLetterQueue);

        Assert.Contains("not json", Encoding.UTF8.GetString(first.Body.Span));
        Assert.Contains("987654", Encoding.UTF8.GetString(second.Body.Span));
        Assert.Equal(0, source.Calls);
        Assert.Null(await env.Channel.BasicGetAsync(IntegrationEnvironment.EventsTestQueue, autoAck: true));
    }

    [Fact]
    public async Task A_transient_failure_is_retried_and_then_succeeds()
    {
        var catalog = NewCatalog();
        var source = new ScriptedCatalogSource(call =>
            call < 3 ? throw new HttpRequestException("Wikidata unavailable") : catalog);
        Start(source);

        var messageId = Guid.NewGuid();
        await env.PublishCommandAsync(messageId, headers: new Dictionary<string, object?>
        {
            [MessagingTopology.CorrelationIdHeader] = "corr-retry",
        });

        var delivery = await env.WaitForMessageAsync(IntegrationEnvironment.EventsTestQueue);

        Assert.Equal(messageId, ReadEvent(delivery).CausationId);
        Assert.Equal(3, source.Calls);
        Assert.Equal("corr-retry", Ids.Text(delivery.BasicProperties.Headers![MessagingTopology.CorrelationIdHeader]));
        Assert.Null(await env.Channel.BasicGetAsync(MessagingTopology.CatalogRefreshDeadLetterQueue, autoAck: true));
    }

    [Fact]
    public async Task A_message_that_keeps_failing_is_dead_lettered_after_the_maximum_attempts()
    {
        var source = new ScriptedCatalogSource(_ => throw new HttpRequestException("Wikidata unavailable"));
        Start(source);

        var messageId = Guid.NewGuid();
        await env.PublishCommandAsync(messageId);

        var dead = await env.WaitForMessageAsync(MessagingTopology.CatalogRefreshDeadLetterQueue);

        Assert.Equal(MessagingTopology.MaxAttempts, source.Calls);
        Assert.Equal(MessagingTopology.MaxAttempts.ToString(), Ids.Text(dead.BasicProperties.Headers![MessagingTopology.AttemptHeader]));
        Assert.Equal(messageId.ToString(), dead.BasicProperties.MessageId);
        Assert.Equal(0, await env.CountProcessedAsync(messageId));
        Assert.Null(await env.Channel.BasicGetAsync(IntegrationEnvironment.EventsTestQueue, autoAck: true));
    }

    [Fact]
    public async Task The_service_is_ready_when_rabbitmq_and_the_database_are_reachable_and_is_always_live()
    {
        Start(new ScriptedCatalogSource(_ => NewCatalog()), otlp: true);
        using var client = _factory!.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        var deadline = Stopwatch.StartNew();
        HttpStatusCode ready;
        do
        {
            ready = (await client.GetAsync("/health/ready")).StatusCode;
            if (ready != HttpStatusCode.OK) await Task.Delay(100);
        }
        while (ready != HttpStatusCode.OK && deadline.Elapsed < TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, ready);
    }

    [Fact]
    public async Task The_service_is_not_ready_when_the_database_is_unreachable()
    {
        Start(new ScriptedCatalogSource(_ => NewCatalog()),
            importerConnection: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=1;Pooling=false");
        using var client = _factory!.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }
}
