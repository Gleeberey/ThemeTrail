namespace ThemeTrail.DataImporter.Fetching;

public static class RouteMetrics
{
    private const double EarthRadiusMeters = 6_371_000;

    /// <summary>Real streets are longer than the straight line between two stops.</summary>
    public const double DetourFactor = 1.3;
    public const double WalkingMetersPerMinute = 80;
    public const int MinutesPerStop = 10;

    public static double HaversineMeters(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        static double Rad(decimal degrees) => (double)degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Estimated walking distance: straight legs between consecutive stops times a detour factor, rounded to 10 m.</summary>
    public static int? EstimateDistanceMeters(IReadOnlyList<(decimal Lat, decimal Lon)> stops)
    {
        if (stops.Count < 2) return null;
        double total = 0;
        for (var i = 1; i < stops.Count; i++)
            total += HaversineMeters(stops[i - 1].Lat, stops[i - 1].Lon, stops[i].Lat, stops[i].Lon);
        return Math.Max(10, (int)(Math.Round(total * DetourFactor / 10) * 10));
    }

    /// <summary>Walking time plus ten minutes per stop, rounded to 5 minutes.</summary>
    public static int EstimateDurationMinutes(int distanceMeters, int stopCount)
    {
        var minutes = distanceMeters / WalkingMetersPerMinute + stopCount * (double)MinutesPerStop;
        return Math.Max(5, (int)(Math.Round(minutes / 5) * 5));
    }
}
