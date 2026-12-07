using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ThemeTrail.Api.Messaging;

/// <summary>Messaging is not needed to serve reads: a lost broker connection is Degraded, never Unhealthy.</summary>
public sealed class RabbitMqHealthCheck(IRabbitMqConnection connection) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(connection.IsConnected
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("RabbitMQ is not connected."));
}
