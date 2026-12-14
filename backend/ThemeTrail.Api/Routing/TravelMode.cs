namespace ThemeTrail.Api.Routing;

/// <summary>Way of travelling between the stops of a route.</summary>
public enum TravelMode
{
    Walking,
    Cycling,
    Driving,
}

public static class TravelModes
{
    /// <summary>Accepted values of the <c>mode</c> query parameter, in display order.</summary>
    public static readonly IReadOnlyList<string> Names = ["walking", "cycling", "driving"];

    /// <summary>Parses a mode name (case-insensitive). Null or empty means walking, the default.</summary>
    public static bool TryParse(string? value, out TravelMode mode)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "":
            case "walking":
                mode = TravelMode.Walking;
                return true;
            case "cycling":
                mode = TravelMode.Cycling;
                return true;
            case "driving":
                mode = TravelMode.Driving;
                return true;
            default:
                mode = default;
                return false;
        }
    }

    public static string ToName(this TravelMode mode) => mode switch
    {
        TravelMode.Walking => "walking",
        TravelMode.Cycling => "cycling",
        TravelMode.Driving => "driving",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };
}
