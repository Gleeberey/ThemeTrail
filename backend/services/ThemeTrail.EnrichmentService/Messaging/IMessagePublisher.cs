using RabbitMQ.Client;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.EnrichmentService.Messaging;

public interface IMessagePublisher
{
    /// <summary>Publishes a persistent JSON message and waits for the broker's publisher confirm.</summary>
    Task PublishAsync(
        string exchange, string routingKey, byte[] body, Guid messageId, IDictionary<string, object?> headers, CancellationToken ct);
}

public sealed class RabbitMqPublisher(RabbitMqConnection connection) : IMessagePublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(
        string exchange, string routingKey, byte[] body, Guid messageId, IDictionary<string, object?> headers, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            ContentType = MessagingTopology.JsonContentType,
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = messageId.ToString(),
            CorrelationId = MessageHeaders.GetString(headers, MessagingTopology.CorrelationIdHeader),
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers,
        };

        await _gate.WaitAsync(ct);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                _channel?.Dispose();
                var conn = await connection.GetAsync(ct);
                _channel = await conn.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                    ct);
            }

            // With confirm tracking enabled the task completes when the broker confirmed the message
            // and throws PublishException when it was nacked or returned.
            await _channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            try
            {
                await _channel.CloseAsync();
            }
            catch (Exception)
            {
                // Best effort during shutdown.
            }
            _channel.Dispose();
        }
        _gate.Dispose();
    }
}
