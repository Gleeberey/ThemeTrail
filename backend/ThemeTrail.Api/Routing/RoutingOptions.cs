namespace ThemeTrail.Api.Routing;

/// <summary>
/// Settings of the on-demand routing integration (section <c>Routing</c>). The defaults target the free
/// FOSSGIS OSRM servers (https://routing.openstreetmap.de), whose usage policy allows at most one request
/// per second, no heavy use, a valid User-Agent and visible attribution.
/// </summary>
public sealed class RoutingOptions
{
    public const string SectionName = "Routing";

    /// <summary>Base address of the routing servers (<c>Routing:BaseUrl</c>).</summary>
    public string BaseUrl { get; set; } = "https://routing.openstreetmap.de/";

    /// <summary>Upper bound for one routing request, including the wait for a free request slot (<c>Routing:TimeoutSeconds</c>).</summary>
    public int TimeoutSeconds { get; set; } = 8;

    /// <summary>
    /// Minimum pause between two requests to the provider from this API instance (<c>Routing:MinRequestInterval</c>);
    /// the FOSSGIS policy allows one request per second.
    /// </summary>
    public TimeSpan MinRequestInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a computed route is served from Redis (<c>Routing:CacheTtl</c>). The OSM data behind the
    /// FOSSGIS servers is refreshed roughly every two days, so a day keeps results reasonably fresh.
    /// </summary>
    public TimeSpan CacheTtl { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// A stop whose nearest point on the network of the chosen mode is farther than this (straight line)
    /// is reported as "finish on foot" (<c>Routing:WalkingApproachThresholdMeters</c>).
    /// </summary>
    public int WalkingApproachThresholdMeters { get; set; } = 50;
}
