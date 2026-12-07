using System.Diagnostics;

namespace ThemeTrail.EnrichmentService;

public static class Telemetry
{
    public const string ServiceName = "themetrail-enrichment";
    public const string ActivitySourceName = "ThemeTrail.EnrichmentService";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}
