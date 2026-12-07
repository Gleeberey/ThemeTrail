namespace ThemeTrail.DataImporter.Routing;

/// <summary>Douglas-Peucker polyline simplification on a local equirectangular projection (metres).</summary>
public static class PathSimplifier
{
    private const double MetersPerDegree = 111_320;

    public static IReadOnlyList<(double Lat, double Lon)> Simplify(
        IReadOnlyList<(double Lat, double Lon)> points, double toleranceMeters)
    {
        if (points.Count <= 2) return points;

        var cosLat = Math.Cos(points.Average(p => p.Lat) * Math.PI / 180);
        var xy = points.Select(p => (X: p.Lon * MetersPerDegree * cosLat, Y: p.Lat * MetersPerDegree)).ToArray();

        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int From, int To)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            var maxDistance = -1.0;
            var index = -1;
            for (var i = from + 1; i < to; i++)
            {
                var d = SegmentDistance(xy[i], xy[from], xy[to]);
                if (d > maxDistance) { maxDistance = d; index = i; }
            }
            if (index < 0 || maxDistance <= toleranceMeters) continue;
            keep[index] = true;
            stack.Push((from, index));
            stack.Push((index, to));
        }
        return points.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>Simplifies with the given tolerance and widens it until the point budget is met.</summary>
    public static IReadOnlyList<(double Lat, double Lon)> SimplifyToBudget(
        IReadOnlyList<(double Lat, double Lon)> points, int maxPoints, double toleranceMeters)
    {
        if (points.Count <= maxPoints) return points;
        var result = Simplify(points, toleranceMeters);
        while (result.Count > maxPoints)
        {
            toleranceMeters *= 1.5;
            result = Simplify(points, toleranceMeters);
        }
        return result;
    }

    private static double SegmentDistance((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0) return Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2));
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared, 0, 1);
        return Math.Sqrt(Math.Pow(p.X - (a.X + t * dx), 2) + Math.Pow(p.Y - (a.Y + t * dy), 2));
    }
}
