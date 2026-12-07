using System.Diagnostics.Metrics;

namespace ThemeTrail.Api.Caching;

/// <summary>OpenTelemetry metrics of the read-through cache (Meter <c>ThemeTrail.Api.Cache</c>).</summary>
public static class CacheMetrics
{
    public const string MeterName = "ThemeTrail.Api.Cache";

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> Hits =
        Meter.CreateCounter<long>("themetrail.cache.hits", description: "Reads served from Redis.");

    public static readonly Counter<long> Misses =
        Meter.CreateCounter<long>("themetrail.cache.misses", description: "Reads that fell through to the database.");

    public static readonly Counter<long> Errors =
        Meter.CreateCounter<long>("themetrail.cache.errors", description: "Redis failures that were bypassed.");

    public static readonly Counter<long> Invalidations =
        Meter.CreateCounter<long>("themetrail.cache.invalidations", description: "City cache invalidations.");
}
