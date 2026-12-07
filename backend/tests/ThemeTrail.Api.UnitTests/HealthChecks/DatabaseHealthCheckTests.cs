using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.HealthChecks;

namespace ThemeTrail.Api.UnitTests.HealthChecks;

public class DatabaseHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_DatabaseUnreachable_ReturnsUnhealthy()
    {
        var options = new DbContextOptionsBuilder<ThemeTrailDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=x;Timeout=1;Pooling=false")
            .Options;
        await using var db = new ThemeTrailDbContext(options);
        var check = new DatabaseHealthCheck(db);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}
