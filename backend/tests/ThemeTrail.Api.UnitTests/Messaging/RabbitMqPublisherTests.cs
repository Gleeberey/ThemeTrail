using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RabbitMQ.Client;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.UnitTests.Support;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.UnitTests.Messaging;

public class RabbitMqPublisherTests
{
    private readonly IRabbitMqConnection _connection = Substitute.For<IRabbitMqConnection>();
    private readonly IConnection _amqp = Substitute.For<IConnection>();
    private readonly IChannel _channel = Substitute.For<IChannel>();
    private readonly TestLogger<RabbitMqCatalogRefreshPublisher> _logger = new();

    private RabbitMqCatalogRefreshPublisher CreatePublisher()
    {
        _channel.IsOpen.Returns(true);
        _amqp.CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>()).Returns(_channel);
        _connection.GetConnectionAsync(Arg.Any<CancellationToken>()).Returns(_amqp);
        return new RabbitMqCatalogRefreshPublisher(_connection, _logger, TimeProvider.System);
    }

    private object[] PublishArguments()
        => _channel.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IChannel.BasicPublishAsync))
            .Select(c => c.GetArguments().Select(a => a!).ToArray())
            .Single();

    [Fact]
    public async Task Publish_SendsPersistentJsonCommand_WithCorrelationAndTraceHeaders_ToTheCommandsExchange()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        await using var publisher = CreatePublisher();

        var command = await publisher.PublishRefreshAsync(7, "corr-123", CancellationToken.None);

        var args = PublishArguments();
        Assert.Equal(MessagingTopology.CommandsExchange, args[0]);
        Assert.Equal(MessagingTopology.CatalogRefreshRequestedRoutingKey, args[1]);
        Assert.Equal(true, args[2]);
        var properties = Assert.IsType<BasicProperties>(args[3]);
        Assert.Equal(DeliveryModes.Persistent, properties.DeliveryMode);
        Assert.Equal(MessagingTopology.JsonContentType, properties.ContentType);
        Assert.Equal(command.MessageId.ToString(), properties.MessageId);
        Assert.Equal("corr-123", properties.Headers![MessagingTopology.CorrelationIdHeader]);
        Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", properties.Headers[MessagingTopology.TraceParentHeader]!.ToString()!);

        var body = JsonSerializer.Deserialize<CatalogRefreshRequested>(((ReadOnlyMemory<byte>)args[4]).Span, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(command, body);
        Assert.Equal(7, command.CityId);
        Assert.NotEqual(Guid.Empty, command.MessageId);

        // Publisher confirms are requested for the channel.
        await _amqp.Received().CreateChannelAsync(
            Arg.Is<CreateChannelOptions?>(o => o!.PublisherConfirmationsEnabled && o.PublisherConfirmationTrackingEnabled),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_WithoutCorrelationId_OmitsTheHeader_AndEachCommandGetsANewMessageId()
    {
        await using var publisher = CreatePublisher();

        var first = await publisher.PublishRefreshAsync(1, null, CancellationToken.None);
        var second = await publisher.PublishRefreshAsync(1, null, CancellationToken.None);

        Assert.NotEqual(first.MessageId, second.MessageId);
        var properties = _channel.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IChannel.BasicPublishAsync))
            .Select(c => (BasicProperties)c.GetArguments()[3]!)
            .First();
        Assert.False(properties.Headers!.ContainsKey(MessagingTopology.CorrelationIdHeader));
    }

    [Fact]
    public async Task BrokerFailure_BecomesMessagePublishException_AndTheChannelIsRecreatedNextTime()
    {
        await using var publisher = CreatePublisher();
        _channel
            .BasicPublishAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<BasicProperties>(), Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask>(_ => throw new RabbitMQ.Client.Exceptions.PublishException(1, false));

        await Assert.ThrowsAsync<MessagePublishException>(() => publisher.PublishRefreshAsync(1, null, CancellationToken.None));
        await Assert.ThrowsAsync<MessagePublishException>(() => publisher.PublishRefreshAsync(1, null, CancellationToken.None));

        await _amqp.Received(2).CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>());
        Assert.Contains(_logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task ConnectionFailure_BecomesMessagePublishException()
    {
        await using var publisher = CreatePublisher();
        _connection.GetConnectionAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("no broker"));

        await Assert.ThrowsAsync<MessagePublishException>(() => publisher.PublishRefreshAsync(1, null, CancellationToken.None));
    }

    [Fact]
    public async Task RabbitMqHealthCheck_IsDegradedWhenDisconnected()
    {
        var check = new RabbitMqHealthCheck(_connection);

        _connection.IsConnected.Returns(false);
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext())).Status);

        _connection.IsConnected.Returns(true);
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
    }
}
