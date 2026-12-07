using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using ThemeTrail.Api.Observability;

namespace ThemeTrail.Api.UnitTests.Observability;

public class TelemetryExtensionsTests
{
    private static WebApplicationBuilder Builder(string? endpoint)
    {
        var builder = WebApplication.CreateBuilder();
        if (endpoint is not null)
        {
            builder.Configuration[TelemetryExtensions.OtlpEndpointKey] = endpoint;
        }
        return builder;
    }

    [Fact]
    public void WithoutEndpoint_RegistersNoTelemetry()
    {
        var builder = Builder(null).AddThemeTrailTelemetry();
        using var app = builder.Build();

        Assert.Null(app.Services.GetService<TracerProvider>());
        Assert.Null(app.Services.GetService<MeterProvider>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankEndpoint_IsTreatedAsDisabled(string endpoint)
        => Assert.False(TelemetryExtensions.IsEnabled(Builder(endpoint).Configuration));

    [Fact]
    public void WithEndpoint_RegistersTracerAndMeterProviders()
    {
        var builder = Builder("http://otel-collector:4317").AddThemeTrailTelemetry();
        using var app = builder.Build();

        Assert.NotNull(app.Services.GetService<TracerProvider>());
        Assert.NotNull(app.Services.GetService<MeterProvider>());
    }
}
