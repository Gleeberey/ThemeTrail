using Microsoft.Extensions.Diagnostics.HealthChecks;
using ThemeTrail.Api.Data;

namespace ThemeTrail.Api.HealthChecks;

public sealed class DatabaseHealthCheck(
    ThemeTrailDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var canConnect = await dbContext.Database
            .CanConnectAsync(cancellationToken);

        return canConnect
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}