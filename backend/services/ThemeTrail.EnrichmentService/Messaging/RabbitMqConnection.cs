using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.EnrichmentService.Messaging;

/// <summary>One shared, automatically recovering RabbitMQ connection.</summary>
public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnection> logger)
    : IAsyncDisposable
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public bool IsOpen => _connection is { IsOpen: true };

    /// <summary>Returns the open connection, connecting (and retrying until the broker is up) when necessary.</summary>
    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true } open) return open;

        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true } existing) return existing;

            var settings = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = settings.Host,
                Port = settings.Port,
                UserName = settings.UserName,
                Password = settings.Password,
                VirtualHost = settings.VirtualHost,
                ClientProvidedName = Telemetry.ServiceName,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
            };

            while (true)
            {
                try
                {
                    _connection = await factory.CreateConnectionAsync(ct);
                    logger.LogInformation("Connected to RabbitMQ at {Host}:{Port}.", settings.Host, settings.Port);
                    return _connection;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "RabbitMQ at {Host}:{Port} is not reachable; retrying.", settings.Host, settings.Port);
                    await Task.Delay(ReconnectDelay, ct);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Idempotently declares what this service uses: the three exchanges, the refresh queue (dead-lettering to
    /// the DLX) with its binding, and the dead-letter queue.
    /// </summary>
    public static async Task DeclareTopologyAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(MessagingTopology.CommandsExchange, ExchangeType.Direct, durable: true, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(MessagingTopology.EventsExchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(MessagingTopology.DeadLetterExchange, ExchangeType.Direct, durable: true, cancellationToken: ct);

        await channel.QueueDeclareAsync(
            MessagingTopology.CatalogRefreshQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = MessagingTopology.DeadLetterExchange,
                ["x-dead-letter-routing-key"] = MessagingTopology.CatalogRefreshDeadLetterQueue,
            },
            cancellationToken: ct);
        await channel.QueueBindAsync(
            MessagingTopology.CatalogRefreshQueue,
            MessagingTopology.CommandsExchange,
            MessagingTopology.CatalogRefreshRequestedRoutingKey,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            MessagingTopology.CatalogRefreshDeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(
            MessagingTopology.CatalogRefreshDeadLetterQueue,
            MessagingTopology.DeadLetterExchange,
            MessagingTopology.CatalogRefreshDeadLetterQueue,
            cancellationToken: ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            try
            {
                await _connection.CloseAsync();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Closing the RabbitMQ connection failed.");
            }
            _connection.Dispose();
        }
        _gate.Dispose();
    }
}
