using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ThemeTrail.Api.Messaging;

/// <summary>
/// One lazily created, auto-recovering AMQP connection shared by the publisher and the consumer.
/// </summary>
public interface IRabbitMqConnection : IAsyncDisposable
{
    bool IsConnected { get; }

    Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken);
}

public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IRabbitMqConnection
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public bool IsConnected => _connection is { IsOpen: true };

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            // An auto-recovering connection object stays valid while the broker is briefly away.
            return _connection;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not null)
            {
                return _connection;
            }

            var settings = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = settings.Host!,
                Port = settings.Port,
                UserName = settings.UserName,
                Password = settings.Password,
                VirtualHost = settings.VirtualHost,
                ClientProvidedName = "themetrail-api",
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
                RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
                NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            try
            {
                await _connection.CloseAsync();
            }
            catch (Exception)
            {
                // Shutting down: the broker may already be gone.
            }

            _connection.Dispose();
        }

        _gate.Dispose();
    }
}
