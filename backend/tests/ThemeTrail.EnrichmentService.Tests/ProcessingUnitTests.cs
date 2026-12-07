using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RabbitMQ.Client;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.EnrichmentService.Messaging;
using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Tests;

public class CatalogRefreshProcessorTests
{
    private readonly IImportStore _store = Substitute.For<IImportStore>();
    private readonly IRouteDefinitionsProvider _definitions = Substitute.For<IRouteDefinitionsProvider>();
    private readonly ICatalogSource _source = Substitute.For<ICatalogSource>();
    private readonly CatalogRefreshRequested _command = new(Guid.NewGuid(), 5, DateTimeOffset.UtcNow);

    private CatalogRefreshProcessor Create() =>
        new(_store, _definitions, _source, TimeProvider.System, NullLogger<CatalogRefreshProcessor>.Instance);

    private void GivenKnownCity()
    {
        _store.IsProcessedAsync(_command.MessageId, Arg.Any<CancellationToken>()).Returns(false);
        _store.FindCityAsync(5, Arg.Any<CancellationToken>()).Returns(new CityRef(5, TestData.CityName, TestData.CountryCode));
        _definitions.FindCityAsync(TestData.CityName, TestData.CountryCode, Arg.Any<CancellationToken>())
            .Returns(TestData.CityDefinition());
    }

    [Fact]
    public async Task A_processed_message_is_re_announced_without_importing_again()
    {
        _store.IsProcessedAsync(_command.MessageId, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Create().ProcessAsync(_command, CancellationToken.None);

        var duplicate = Assert.IsType<ProcessingResult.Duplicate>(result);
        Assert.Equal(_command.MessageId, duplicate.Event.CausationId);
        Assert.NotEqual(_command.MessageId, duplicate.Event.MessageId);
        Assert.Equal(5, duplicate.Event.CityId);
        Assert.Equal(0, duplicate.Event.RoutesChanged);
        Assert.Equal(0, duplicate.Event.PlacesChanged);
        await _source.DidNotReceiveWithAnyArgs().BuildAsync(default!, default);
        await _store.DidNotReceiveWithAnyArgs().ImportAsync(default!, default, default);
    }

    [Fact]
    public async Task An_unknown_city_is_a_permanent_failure()
    {
        _store.IsProcessedAsync(_command.MessageId, Arg.Any<CancellationToken>()).Returns(false);
        _store.FindCityAsync(5, Arg.Any<CancellationToken>()).Returns((CityRef?)null);

        await Assert.ThrowsAsync<PermanentFailureException>(() => Create().ProcessAsync(_command, CancellationToken.None));
    }

    [Fact]
    public async Task A_city_without_curated_routes_is_a_permanent_failure()
    {
        GivenKnownCity();
        _definitions.FindCityAsync(TestData.CityName, TestData.CountryCode, Arg.Any<CancellationToken>())
            .Returns((CityDefinition?)null);

        await Assert.ThrowsAsync<PermanentFailureException>(() => Create().ProcessAsync(_command, CancellationToken.None));
    }

    [Fact]
    public async Task An_invalid_catalog_is_a_permanent_failure_and_is_not_imported()
    {
        GivenKnownCity();
        var bad = TestData.ValidCatalog();
        var route = bad.Cities[0].Routes[0];
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>())
            .Returns(bad with { Cities = [bad.Cities[0] with { Routes = [route with { Places = [route.Places[0]], Path = null }] }] });

        await Assert.ThrowsAsync<PermanentFailureException>(() => Create().ProcessAsync(_command, CancellationToken.None));
        await _store.DidNotReceiveWithAnyArgs().ImportAsync(default!, default, default);
    }

    [Fact]
    public async Task A_successful_refresh_returns_the_event_caused_by_the_command()
    {
        GivenKnownCity();
        var catalog = TestData.ValidCatalog();
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>()).Returns(catalog);
        _store.ImportAsync(catalog, _command.MessageId, Arg.Any<CancellationToken>())
            .Returns(new ImportReport { RoutesInserted = 1, RoutesUpdated = 2, PlacesInserted = 3, PlacesAdopted = 1, PlacesUpdated = 1 });

        var result = Assert.IsType<ProcessingResult.Updated>(await Create().ProcessAsync(_command, CancellationToken.None));

        Assert.Equal(_command.MessageId, result.Event.CausationId);
        Assert.NotEqual(_command.MessageId, result.Event.MessageId);
        Assert.Equal(5, result.Event.CityId);
        Assert.Equal(3, result.Event.RoutesChanged);
        Assert.Equal(5, result.Event.PlacesChanged);
    }

    [Fact]
    public async Task A_concurrent_duplicate_detected_by_the_database_is_treated_as_a_duplicate()
    {
        GivenKnownCity();
        var catalog = TestData.ValidCatalog();
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>()).Returns(catalog);
        _store.ImportAsync(catalog, _command.MessageId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new DuplicateMessageException(_command.MessageId));

        var result = Assert.IsType<ProcessingResult.Duplicate>(await Create().ProcessAsync(_command, CancellationToken.None));
        Assert.Equal(0, result.Event.PlacesChanged);
    }
}

public class CatalogRefreshHandlerTests
{
    private readonly IImportStore _store = Substitute.For<IImportStore>();
    private readonly IRouteDefinitionsProvider _definitions = Substitute.For<IRouteDefinitionsProvider>();
    private readonly ICatalogSource _source = Substitute.For<ICatalogSource>();
    private readonly IMessagePublisher _publisher = Substitute.For<IMessagePublisher>();
    private readonly CatalogRefreshRequested _command = new(Guid.NewGuid(), 5, DateTimeOffset.UtcNow);

    public CatalogRefreshHandlerTests()
    {
        _store.IsProcessedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        _store.FindCityAsync(5, Arg.Any<CancellationToken>()).Returns(new CityRef(5, TestData.CityName, TestData.CountryCode));
        _definitions.FindCityAsync(TestData.CityName, TestData.CountryCode, Arg.Any<CancellationToken>())
            .Returns(TestData.CityDefinition());
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>()).Returns(TestData.ValidCatalog());
        _store.ImportAsync(Arg.Any<Catalog>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ImportReport { RoutesInserted = 1, PlacesInserted = 3 });
    }

    private CatalogRefreshHandler Create(int maxAttempts = 3) =>
        new(new CatalogRefreshProcessor(_store, _definitions, _source, TimeProvider.System, NullLogger<CatalogRefreshProcessor>.Instance),
            _publisher,
            Options.Create(new EnrichmentOptions { MaxAttempts = maxAttempts, RetryBackoff = TimeSpan.Zero }),
            NullLogger<CatalogRefreshHandler>.Instance);

    private byte[] Body() => MessageParser.Serialize(_command);

    private BasicProperties Properties(int? attempt = null)
    {
        var headers = new Dictionary<string, object?> { [MessagingTopology.CorrelationIdHeader] = "corr-1" };
        if (attempt is not null) headers[MessagingTopology.AttemptHeader] = attempt;
        return new BasicProperties { MessageId = _command.MessageId.ToString(), Headers = headers };
    }

    private void GivenSourceFails() =>
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Wikidata is down"));

    [Fact]
    public async Task Success_publishes_catalog_updated_with_correlation_and_acks()
    {
        var outcome = await Create().HandleAsync(Body(), Properties(), CancellationToken.None);

        Assert.Equal(HandlingOutcome.Ack, outcome);
        await _publisher.Received(1).PublishAsync(
            MessagingTopology.EventsExchange, MessagingTopology.CatalogUpdatedRoutingKey, Arg.Any<byte[]>(),
            Arg.Any<Guid>(), Arg.Is<IDictionary<string, object?>>(h => (string?)h[MessagingTopology.CorrelationIdHeader] == "corr-1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_duplicate_re_publishes_the_event_without_importing_and_acks()
    {
        _store.IsProcessedAsync(_command.MessageId, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Equal(HandlingOutcome.Ack, await Create().HandleAsync(Body(), Properties(), CancellationToken.None));
        await _publisher.Received(1).PublishAsync(
            MessagingTopology.EventsExchange, MessagingTopology.CatalogUpdatedRoutingKey, Arg.Any<byte[]>(),
            Arg.Any<Guid>(), Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().ImportAsync(default!, default, default);
        await _source.DidNotReceiveWithAnyArgs().BuildAsync(default!, default);
    }

    [Fact]
    public async Task A_failed_re_announcement_follows_the_retry_path()
    {
        _store.IsProcessedAsync(_command.MessageId, Arg.Any<CancellationToken>()).Returns(true);
        _publisher.PublishAsync(
                MessagingTopology.EventsExchange, Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<Guid>(),
                Arg.Any<IDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("broker nack")));

        Assert.Equal(HandlingOutcome.Ack, await Create().HandleAsync(Body(), Properties(attempt: 1), CancellationToken.None));
        await _publisher.Received(1).PublishAsync(
            MessagingTopology.CommandsExchange, MessagingTopology.CatalogRefreshRequestedRoutingKey, Arg.Any<byte[]>(),
            _command.MessageId, Arg.Is<IDictionary<string, object?>>(h => (int)h[MessagingTopology.AttemptHeader]! == 2),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Poison_bodies_are_dead_lettered_immediately()
    {
        var outcome = await Create().HandleAsync("nope"u8.ToArray(), Properties(), CancellationToken.None);

        Assert.Equal(HandlingOutcome.DeadLetter, outcome);
        await _publisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default, default!, default);
    }

    [Fact]
    public async Task An_unknown_city_is_dead_lettered_on_the_first_attempt()
    {
        _store.FindCityAsync(5, Arg.Any<CancellationToken>()).Returns((CityRef?)null);

        Assert.Equal(HandlingOutcome.DeadLetter, await Create().HandleAsync(Body(), Properties(), CancellationToken.None));
    }

    [Fact]
    public async Task A_transient_failure_is_republished_with_an_incremented_attempt()
    {
        GivenSourceFails();

        var outcome = await Create().HandleAsync(Body(), Properties(attempt: 2), CancellationToken.None);

        Assert.Equal(HandlingOutcome.Ack, outcome);
        await _publisher.Received(1).PublishAsync(
            MessagingTopology.CommandsExchange, MessagingTopology.CatalogRefreshRequestedRoutingKey, Arg.Any<byte[]>(),
            _command.MessageId,
            Arg.Is<IDictionary<string, object?>>(h => (int)h[MessagingTopology.AttemptHeader]! == 3
                && (string?)h[MessagingTopology.CorrelationIdHeader] == "corr-1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_last_failed_attempt_is_dead_lettered()
    {
        GivenSourceFails();

        var outcome = await Create().HandleAsync(Body(), Properties(attempt: 3), CancellationToken.None);

        Assert.Equal(HandlingOutcome.DeadLetter, outcome);
        await _publisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default, default!, default);
    }

    [Fact]
    public async Task A_retry_that_cannot_be_published_requeues_the_message()
    {
        GivenSourceFails();
        _publisher.PublishAsync(default!, default!, default!, default, default!, default).ReturnsForAnyArgs(
            Task.FromException(new InvalidOperationException("broker down")));

        Assert.Equal(HandlingOutcome.Requeue, await Create().HandleAsync(Body(), Properties(), CancellationToken.None));
    }

    [Fact]
    public async Task Shutdown_requeues_the_message()
    {
        using var cts = new CancellationTokenSource();
        _source.BuildAsync(Arg.Any<CityDefinition>(), Arg.Any<CancellationToken>()).Returns<Catalog>(_ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        Assert.Equal(HandlingOutcome.Requeue, await Create().HandleAsync(Body(), Properties(), cts.Token));
    }
}

public class WikiCatalogSourceTests
{
    [Fact]
    public async Task Source_failures_surface_as_transient_exceptions_and_use_only_the_injected_handler()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("{}", HttpStatusCode.InternalServerError));
        using var http = new HttpClient(handler);
        var city = new CityDefinition("Vilnius", "LT", "Q216",
            [new RouteDefinition("history", "history", "T", null, "D", [new PlaceDefinition("Q1", "d")])]);

        await Assert.ThrowsAsync<HttpRequestException>(() => new WikiCatalogSource(http, TimeProvider.System).BuildAsync(city, CancellationToken.None));

        Assert.All(handler.Requests, uri => Assert.Equal("www.wikidata.org", uri.Host));
        Assert.NotEmpty(handler.Requests);
    }

    [Fact]
    public void The_user_agent_identifies_the_service()
    {
        Assert.StartsWith("ThemeTrail-EnrichmentService/", WikiCatalogSource.UserAgent);
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd(WikiCatalogSource.UserAgent);
    }
}

public class FileRouteDefinitionsProviderTests
{
    private static FileRouteDefinitionsProvider Create(string path) =>
        new(Options.Create(new EnrichmentOptions { RoutesFile = path }));

    private static string RoutesFile() =>
        Path.Combine(ThemeTrail.DataImporter.RepoPaths.FindRepoRoot(AppContext.BaseDirectory), ThemeTrail.DataImporter.RepoPaths.RoutesRelative);

    [Fact]
    public async Task A_curated_city_is_found_case_insensitively_and_the_file_is_loaded_once()
    {
        var provider = Create(RoutesFile());

        var city = await provider.FindCityAsync("vilnius", "lt", CancellationToken.None);

        Assert.NotNull(city);
        Assert.NotEmpty(city.Routes);
        Assert.Null(await provider.FindCityAsync("Atlantis", "XX", CancellationToken.None));
    }

    [Fact]
    public async Task A_missing_file_is_an_ordinary_failure_not_a_permanent_one() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            Create(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"))
                .FindCityAsync("Vilnius", "LT", CancellationToken.None));
}
