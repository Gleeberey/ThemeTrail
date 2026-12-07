using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.EnrichmentService.Messaging;

/// <summary>
/// Consumes <see cref="CatalogRefreshRequested"/> with manual acknowledgements and prefetch 1,
/// so one city is refreshed at a time.
/// </summary>
public sealed class CatalogRefreshConsumer(
    RabbitMqConnection connection,
    CatalogRefreshHandler handler,
    ILogger<CatalogRefreshConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var conn = await connection.GetAsync(stoppingToken);
            await using var channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
            await RabbitMqConnection.DeclareTopologyAsync(channel, stoppingToken);
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, stoppingToken);
            await channel.BasicConsumeAsync(MessagingTopology.CatalogRefreshQueue, autoAck: false, consumer, stoppingToken);
            logger.LogInformation("Consuming {Queue}.", MessagingTopology.CatalogRefreshQueue);

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stopping)
    {
        HandlingOutcome outcome;
        try
        {
            outcome = await handler.HandleAsync(delivery.Body, delivery.BasicProperties, stopping);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error while handling delivery {DeliveryTag}; the message is requeued.", delivery.DeliveryTag);
            outcome = HandlingOutcome.Requeue;
        }

        try
        {
            switch (outcome)
            {
                case HandlingOutcome.Ack:
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
                    break;
                case HandlingOutcome.DeadLetter:
                    await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                    break;
                default:
                    await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
                    break;
            }
        }
        catch (Exception ex)
        {
            // The channel is gone; the broker redelivers the message and idempotency protects the import.
            logger.LogError(ex, "Could not acknowledge delivery {DeliveryTag}.", delivery.DeliveryTag);
        }
    }
}
