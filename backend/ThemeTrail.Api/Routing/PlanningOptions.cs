namespace ThemeTrail.Api.Routing;

/// <summary>Settings of the automatic route planner (section <c>Planning</c>).</summary>
public sealed class PlanningOptions
{
    public const string SectionName = "Planning";

    /// <summary>Time spent at every place, added to the walking time (<c>Planning:MinutesPerStop</c>).</summary>
    public int MinutesPerStop { get; set; } = 10;

    /// <summary>Most places in one planned walk (<c>Planning:MaxStops</c>).</summary>
    public int MaxStops { get; set; } = 6;

    /// <summary>
    /// A start farther than this (straight line) from every candidate place is rejected as outside the city
    /// (<c>Planning:MaxStartDistanceMeters</c>).
    /// </summary>
    public int MaxStartDistanceMeters { get; set; } = 10_000;

    /// <summary>
    /// When at least this many minutes of the budget are left, the answer suggests a shorter walk or another
    /// theme (<c>Planning:SpareTimeNoticeMinutes</c>).
    /// </summary>
    public int SpareTimeNoticeMinutes { get; set; } = 30;

    /// <summary>Detour factor of the estimate used when the routing provider is unavailable.</summary>
    public double EstimateDetourFactor { get; set; } = 1.3;

    /// <summary>Walking speed of the estimate used when the routing provider is unavailable.</summary>
    public double EstimateMetersPerMinute { get; set; } = 80;
}
