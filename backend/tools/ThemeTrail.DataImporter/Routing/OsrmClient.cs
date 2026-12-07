using System.Globalization;
using System.Text.Json;

namespace ThemeTrail.DataImporter.Routing;

public sealed record OsrmRoute(IReadOnlyList<(double Lat, double Lon)> Points, double DistanceMeters, double DurationSeconds);

/// <summary>
/// Client of the FOSSGIS OSRM foot router (light use only: callers must pace their requests).
/// Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors.
/// </summary>
public sealed class OsrmClient(HttpClient http, string? baseUrl = null)
{
    public const string DefaultBaseUrl = "https://routing.openstreetmap.de/routed-foot/route/v1/foot/";
    public const string Source = "osrm-foot";
    public const string Attribution = "Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors";

    private readonly string _baseUrl = baseUrl ?? DefaultBaseUrl;

    public static string BuildUrl(string baseUrl, IReadOnlyList<(decimal Lat, decimal Lon)> stops)
    {
        var coordinates = string.Join(';', stops.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Lon},{s.Lat}")));
        return $"{baseUrl}{coordinates}?overview=full&geometries=geojson&steps=false";
    }

    public async Task<OsrmRoute> GetRouteAsync(IReadOnlyList<(decimal Lat, decimal Lon)> stops, CancellationToken ct)
    {
        if (stops.Count < 2) throw new ArgumentException("At least two stops are required.", nameof(stops));

        using var response = await http.GetAsync(BuildUrl(_baseUrl, stops), ct);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(ct));
    }

    public static OsrmRoute Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
        if (code != "Ok")
            throw new InvalidDataException($"OSRM returned code '{code ?? "(none)"}'.");
        if (!root.TryGetProperty("routes", out var routes) || routes.ValueKind != JsonValueKind.Array || routes.GetArrayLength() == 0)
            throw new InvalidDataException("OSRM response contains no routes.");

        var route = routes[0];
        if (!route.TryGetProperty("distance", out var distance) || !route.TryGetProperty("duration", out var duration)
            || !route.TryGetProperty("geometry", out var geometry)
            || !geometry.TryGetProperty("coordinates", out var coordinates) || coordinates.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("OSRM route is missing distance, duration or geometry.");

        var points = new List<(double Lat, double Lon)>();
        foreach (var pair in coordinates.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2)
                throw new InvalidDataException("OSRM geometry contains a malformed coordinate.");
            points.Add((pair[1].GetDouble(), pair[0].GetDouble()));   // GeoJSON is [lon, lat]
        }
        if (points.Count < 2) throw new InvalidDataException("OSRM geometry has fewer than two points.");

        return new OsrmRoute(points, distance.GetDouble(), duration.GetDouble());
    }
}
