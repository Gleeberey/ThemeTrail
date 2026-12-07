using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace ThemeTrail.Api.Caching;

/// <summary>
/// The cache is optional: when Redis is down the API still serves from PostgreSQL, so the check
/// reports Degraded (readiness stays 200) and never Unhealthy.
/// </summary>
public sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!redis.IsConnected)
        {
            return HealthCheckResult.Degraded("Redis is not connected; requests are served from the database.");
        }

        try
        {
            var latency = await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis ping {latency.TotalMilliseconds:F1} ms.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Degraded("Redis ping failed.", ex);
        }
    }
}
