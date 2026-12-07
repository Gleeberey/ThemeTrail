using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Routing;

/// <summary>Computes the walking path of every route once (catalog build time) and stores it in the catalog.</summary>
public sealed class PathBuilder(OsrmClient osrm, TimeSpan? requestDelay = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    public const int MaxPoints = 800;
    public const double SimplifyToleranceMeters = 3;

    /// <summary>FOSSGIS usage policy: light use, sequential requests with a pause.</summary>
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(1100);

    private readonly TimeSpan _requestDelay = requestDelay ?? DefaultDelay;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public async Task<Catalog> ApplyAsync(Catalog catalog, TextWriter log, CancellationToken ct)
    {
        var first = true;
        var cities = new List<CatalogCity>();
        foreach (var city in catalog.Cities)
        {
            var routes = new List<CatalogRoute>();
            foreach (var route in city.Routes)
            {
                var stops = Stops(route);
                if (stops.Count < 2) { routes.Add(route); continue; }

                if (!first) await _delay(_requestDelay, ct);
                first = false;

                var osrmRoute = await osrm.GetRouteAsync(stops, ct);
                var path = ToPath(osrmRoute);
                await log.WriteLineAsync(
                    $"  {city.Name}/{route.Slug}: {path.Coordinates.Count} points, {path.DistanceMeters} m, {path.DurationMinutes} min.");
                routes.Add(route with { DistanceMeters = path.DistanceMeters, DurationMinutes = path.DurationMinutes, Path = path });
            }
            cities.Add(city with { Routes = routes });
        }
        return catalog with { Cities = cities };
    }

    public static IReadOnlyList<(decimal Lat, decimal Lon)> Stops(CatalogRoute route) =>
        route.Places
            .Where(p => p.Latitude is not null && p.Longitude is not null)
            .Select(p => (p.Latitude!.Value, p.Longitude!.Value))
            .ToList();

    public static CatalogPath ToPath(OsrmRoute route)
    {
        var points = PathSimplifier.SimplifyToBudget(route.Points, MaxPoints, SimplifyToleranceMeters);
        var coordinates = points.Select(p => new[] { Math.Round(p.Lat, 6), Math.Round(p.Lon, 6) }).ToList();
        return new CatalogPath(
            coordinates,
            (int)Math.Round(route.DistanceMeters),
            Math.Max(1, (int)Math.Ceiling(route.DurationSeconds / 60)),
            OsrmClient.Source,
            OsrmClient.Attribution);
    }
}
