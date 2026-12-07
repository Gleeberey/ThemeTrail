using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.Messaging;

/// <summary>
/// Consumes <c>catalog.updated</c> events and invalidates the city cache. Manual acknowledgements;
/// malformed messages and messages that keep failing go to the dead-letter queue.
/// </summary>
public sealed class CatalogUpdatedConsumer(
    IRabbitMqConnection connection,
    CatalogUpdatedHandler handler,
    IOptions<RabbitMqOptions> options,
    ILogger<CatalogUpdatedConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IChannel? channel = null;

        while (channel is null && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                channel = await OpenChannelAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex,
                    "Cannot start the CatalogUpdated consumer; retrying in {Delay}.", options.Value.ReconnectDelay);
                await DelayAsync(options.Value.ReconnectDelay, stoppingToken);
            }
        }

        if (channel is null)
        {
            return;
        }

        // The client recovers the connection, the channel and the consumer by itself.
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }

        await channel.DisposeAsync();
    }

    /// <summary>Idempotently declares the topology used by the API.</summary>
    public static async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            MessagingTopology.EventsExchange, ExchangeType.Topic, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            MessagingTopology.DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);

        // Rejected messages are routed by the dead-letter queue's own name.
        await channel.QueueDeclareAsync(
            MessagingTopology.CatalogUpdatedApiDeadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            MessagingTopology.CatalogUpdatedApiDeadLetterQueue,
            MessagingTopology.DeadLetterExchange,
            MessagingTopology.CatalogUpdatedApiDeadLetterQueue,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            MessagingTopology.CatalogUpdatedApiQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = MessagingTopology.DeadLetterExchange,
                ["x-dead-letter-routing-key"] = MessagingTopology.CatalogUpdatedApiDeadLetterQueue
            },
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            MessagingTopology.CatalogUpdatedApiQueue,
            MessagingTopology.EventsExchange,
            MessagingTopology.CatalogUpdatedRoutingKey,
            cancellationToken: cancellationToken);
    }

    private async Task<IChannel> OpenChannelAsync(CancellationToken cancellationToken)
    {
        var conn = await connection.GetConnectionAsync(cancellationToken);
        var channel = await conn.CreateChannelAsync(cancellationToken: cancellationToken);

        try
        {
            await DeclareTopologyAsync(channel, cancellationToken);
            await channel.BasicQosAsync(0, options.Value.Prefetch, global: false, cancellationToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, cancellationToken);
            await channel.BasicConsumeAsync(
                MessagingTopology.CatalogUpdatedApiQueue, autoAck: false, consumer, cancellationToken);

            logger.LogInformation("Consuming {Queue}.", MessagingTopology.CatalogUpdatedApiQueue);
            return channel;
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        try
        {
            var headers = delivery.BasicProperties.Headers;
            var disposition = await handler.HandleAsync(delivery.Body, headers, cancellationToken);

            switch (disposition)
            {
                case Disposition.Ack:
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
                    break;

                case Disposition.Retry:
                    await RetryAsync(channel, delivery, cancellationToken);
                    break;

                default:
                    await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down: the unacknowledged message is redelivered later.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error while handling a delivery; requeueing it.");
            try
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken);
            }
            catch (Exception nackFailure)
            {
                logger.LogWarning(nackFailure, "Could not nack the delivery; the broker will redeliver it.");
            }
        }
    }

    /// <summary>Publishes the message again to the same queue with x-attempt incremented, then acknowledges the original.</summary>
    private async Task RetryAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        var attempt = MessagingTelemetry.GetAttempt(delivery.BasicProperties.Headers);

        var headers = new Dictionary<string, object?>();
        foreach (var header in delivery.BasicProperties.Headers ?? new Dictionary<string, object?>())
        {
            headers[header.Key] = header.Value;
        }

        headers[MessagingTopology.AttemptHeader] = (attempt + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

        var properties = new BasicProperties(delivery.BasicProperties) { Headers = headers };

        await DelayAsync(TimeSpan.FromTicks(options.Value.RetryDelay.Ticks * attempt), cancellationToken);

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingTopology.CatalogUpdatedApiQueue,
            mandatory: false,
            basicProperties: properties,
            body: delivery.Body,
            cancellationToken);
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
    }

    private static async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        try
        {
            await Task.Delay(delay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }
    }
}
