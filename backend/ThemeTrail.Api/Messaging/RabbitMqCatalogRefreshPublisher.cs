using System.Diagnostics;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.Messaging;

/// <summary>
/// Publishes commands persistently with publisher confirms. The command exchange is declared here
/// (idempotent); the consumer queue belongs to the Enrichment service, so an unroutable command is
/// returned by the broker (mandatory) and reported as a failure instead of being lost silently.
/// </summary>
public sealed class RabbitMqCatalogRefreshPublisher(
    IRabbitMqConnection connection,
    ILogger<RabbitMqCatalogRefreshPublisher> logger,
    TimeProvider timeProvider) : ICatalogRefreshPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public bool IsEnabled => true;

    public async Task<CatalogRefreshRequested> PublishRefreshAsync(
        int cityId, string? correlationId, CancellationToken cancellationToken)
    {
        var message = new CatalogRefreshRequested(Guid.NewGuid(), cityId, timeProvider.GetUtcNow());

        using var activity = MessagingTelemetry.Source.StartActivity(
            "catalog.refresh.requested publish", ActivityKind.Producer);

        var headers = new Dictionary<string, object?>();
        if (!string.IsNullOrEmpty(correlationId))
        {
            headers[MessagingTopology.CorrelationIdHeader] = correlationId;
        }

        // Without a listener the producer activity is not created: propagate the request's activity.
        MessagingTelemetry.InjectTraceContext(activity ?? Activity.Current, headers);

        var properties = new BasicProperties
        {
            ContentType = MessagingTopology.JsonContentType,
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = message.MessageId.ToString(),
            Type = nameof(CatalogRefreshRequested),
            Timestamp = new AmqpTimestamp(message.RequestedAtUtc.ToUnixTimeSeconds()),
            Headers = headers
        };

        var body = JsonSerializer.SerializeToUtf8Bytes(message, Json);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            await channel.BasicPublishAsync(
                MessagingTopology.CommandsExchange,
                MessagingTopology.CatalogRefreshRequestedRoutingKey,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The channel may be broken (returned/nacked message, broker gone): start fresh next time.
            await DiscardChannelAsync();
            logger.LogWarning(ex, "Publishing CatalogRefreshRequested {MessageId} failed.", message.MessageId);
            activity?.SetStatus(ActivityStatusCode.Error);
            throw new MessagePublishException("The refresh command could not be delivered to the broker.", ex);
        }
        finally
        {
            _gate.Release();
        }

        logger.LogInformation(
            "Published CatalogRefreshRequested {MessageId} for city {CityId}.", message.MessageId, cityId);
        return message;
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await DiscardChannelAsync();

        var conn = await connection.GetConnectionAsync(cancellationToken);
        var channel = await conn.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);

        await channel.ExchangeDeclareAsync(
            MessagingTopology.CommandsExchange, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);

        _channel = channel;
        return channel;
    }

    private async Task DiscardChannelAsync()
    {
        var channel = _channel;
        _channel = null;
        if (channel is null)
        {
            return;
        }

        try
        {
            await channel.DisposeAsync();
        }
        catch (Exception ex) when (ex is AlreadyClosedException or OperationInterruptedException or ObjectDisposedException)
        {
            // Already gone.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DiscardChannelAsync();
        _gate.Dispose();
    }
}
