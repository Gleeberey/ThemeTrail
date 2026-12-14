using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ThemeTrail.Api.Routing;

/// <summary>A stop as given to the provider (coordinates in WGS 84).</summary>
public readonly record struct RoutingStop(double Latitude, double Longitude);

/// <summary>Where the provider attached a stop to its network, and how far that is from the stop (straight line).</summary>
public sealed record ProviderWaypoint(double Latitude, double Longitude, double SnapDistanceMeters);

/// <summary>One leg of a route: from stop i to stop i + 1.</summary>
public sealed record ProviderLeg(double DistanceMeters, double DurationSeconds);

/// <summary>A route as computed by the provider.</summary>
public sealed record ProviderRoute(
    IReadOnlyList<double[]> Coordinates,
    double DistanceMeters,
    double DurationSeconds,
    IReadOnlyList<ProviderLeg> Legs,
    IReadOnlyList<ProviderWaypoint> Waypoints);

/// <summary>The routing provider failed (timeout, HTTP error, rate limit, invalid payload).</summary>
public sealed class RoutingUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The provider answered, but no route exists between the stops for the chosen mode.</summary>
public sealed class NoRouteFoundException(string message) : Exception(message);

/// <summary>Computes routes on a road or path network.</summary>
public interface IRoutingProvider
{
    /// <exception cref="RoutingUnavailableException">The provider failed.</exception>
    /// <exception cref="NoRouteFoundException">The stops cannot be connected with this mode.</exception>
    Task<ProviderRoute> GetRouteAsync(TravelMode mode, IReadOnlyList<RoutingStop> stops, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps requests of this process to the provider at least <see cref="RoutingOptions.MinRequestInterval"/>
/// apart (singleton). Waiting counts against the caller's timeout.
/// </summary>
public sealed class RoutingRequestGate(IOptions<RoutingOptions> options, TimeProvider time)
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            var wait = _lastRequest + options.Value.MinRequestInterval - time.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, time, cancellationToken);
            _lastRequest = time.GetUtcNow();
            return new Releaser(_semaphore);
        }
        catch
        {
            _semaphore.Release();
            throw;
        }
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) semaphore.Release();
        }
    }
}

/// <summary>
/// Typed client of the FOSSGIS OSRM servers. Each travel mode has its own server and routing profile
/// (<c>routed-foot</c>, <c>routed-bike</c>, <c>routed-car</c>); the server prefix selects the profile.
/// Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors (ODbL).
/// </summary>
public sealed class OsrmRoutingClient(
    HttpClient http,
    RoutingRequestGate gate,
    ILogger<OsrmRoutingClient> logger) : IRoutingProvider
{
    public const string ProviderName = "FOSSGIS OSRM";
    public const string Attribution = "Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors";

    /// <summary>Server path of the routing profile of each mode.</summary>
    public static string ProfilePath(TravelMode mode) => mode switch
    {
        TravelMode.Walking => "routed-foot/route/v1/foot/",
        TravelMode.Cycling => "routed-bike/route/v1/bike/",
        TravelMode.Driving => "routed-car/route/v1/driving/",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    public static string BuildRequestUri(TravelMode mode, IReadOnlyList<RoutingStop> stops)
    {
        var coordinates = string.Join(';', stops.Select(s =>
            string.Create(CultureInfo.InvariantCulture, $"{s.Longitude:0.######},{s.Latitude:0.######}")));
        return $"{ProfilePath(mode)}{coordinates}?overview=full&geometries=geojson&steps=false";
    }

    public async Task<ProviderRoute> GetRouteAsync(
        TravelMode mode, IReadOnlyList<RoutingStop> stops, CancellationToken cancellationToken)
    {
        if (stops.Count < 2) throw new ArgumentException("At least two stops are required.", nameof(stops));

        // HttpClient.Timeout stops at the headers with ResponseHeadersRead; the same budget also covers the gate.
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(http.Timeout);

        try
        {
            using var slot = await gate.EnterAsync(requestTimeout.Token);
            using var response = await http.GetAsync(
                BuildRequestUri(mode, stops), HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);

            await using var stream = await response.Content.ReadAsStreamAsync(requestTimeout.Token);
            JsonDocument? document = null;
            try
            {
                document = await JsonDocument.ParseAsync(stream, cancellationToken: requestTimeout.Token);
            }
            catch (JsonException) when (!response.IsSuccessStatusCode)
            {
                // Error pages are not always JSON; the status code decides below.
            }

            using (document)
            {
                // OSRM answers 400 with code "NoRoute"/"NoSegment" when the stops cannot be connected.
                var code = document?.RootElement.TryGetProperty("code", out var c) == true ? c.GetString() : null;
                if (code is "NoRoute" or "NoSegment")
                {
                    logger.LogInformation("Routing provider found no {Mode} route ({Code}) for {Stops} stops",
                        mode.ToName(), code, stops.Count);
                    throw new NoRouteFoundException($"No {mode.ToName()} route connects these stops.");
                }

                if (!response.IsSuccessStatusCode || document is null)
                {
                    logger.LogWarning("Routing provider {Provider} answered {StatusCode} for mode {Mode}",
                        ProviderName, (int)response.StatusCode, mode.ToName());
                    throw new RoutingUnavailableException(response.StatusCode == HttpStatusCode.TooManyRequests
                        ? "The routing provider rate limit is reached."
                        : $"The routing provider answered {(int)response.StatusCode}.");
                }

                return Parse(document.RootElement, stops.Count);
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Routing provider {Provider} timed out after {TimeoutSeconds} s for mode {Mode}",
                ProviderName, http.Timeout.TotalSeconds, mode.ToName());
            throw new RoutingUnavailableException("The routing provider did not answer in time.", ex);
        }
        catch (JsonException ex)
        {
            // A successful status with a body that is not JSON (for example a proxy error page).
            logger.LogWarning("Routing provider {Provider} returned a body that is not JSON for mode {Mode}",
                ProviderName, mode.ToName());
            throw new RoutingUnavailableException("The routing provider returned an invalid response.", ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Routing provider {Provider} is unreachable: {Error}", ProviderName, ex.Message);
            throw new RoutingUnavailableException("The routing provider is unreachable.", ex);
        }
    }

    /// <summary>Validates and converts an OSRM route response (GeoJSON geometry, [lon, lat] pairs).</summary>
    /// <exception cref="RoutingUnavailableException">The payload is not a usable route.</exception>
    public static ProviderRoute Parse(JsonElement root, int stopCount)
    {
        try
        {
            var code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
            if (code != "Ok") throw new FormatException($"code '{code ?? "(none)"}'");

            var route = root.GetProperty("routes")[0];
            var coordinates = new List<double[]>();
            foreach (var pair in route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray())
            {
                var lon = pair[0].GetDouble();
                var lat = pair[1].GetDouble();
                if (!double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                    throw new FormatException("coordinate out of range");
                coordinates.Add([lat, lon]);
            }
            if (coordinates.Count < 2) throw new FormatException("geometry has fewer than two points");

            var legs = route.GetProperty("legs").EnumerateArray()
                .Select(l => new ProviderLeg(l.GetProperty("distance").GetDouble(), l.GetProperty("duration").GetDouble()))
                .ToList();
            var waypoints = root.GetProperty("waypoints").EnumerateArray()
                .Select(w =>
                {
                    var location = w.GetProperty("location");
                    return new ProviderWaypoint(location[1].GetDouble(), location[0].GetDouble(),
                        w.TryGetProperty("distance", out var d) ? d.GetDouble() : 0);
                })
                .ToList();
            if (legs.Count != stopCount - 1 || waypoints.Count != stopCount)
                throw new FormatException("legs or waypoints do not match the stops");

            return new ProviderRoute(coordinates, route.GetProperty("distance").GetDouble(),
                route.GetProperty("duration").GetDouble(), legs, waypoints);
        }
        catch (Exception ex) when (ex is FormatException or KeyNotFoundException or InvalidOperationException
                                       or IndexOutOfRangeException)
        {
            throw new RoutingUnavailableException($"The routing provider returned an unusable route ({ex.Message}).", ex);
        }
    }
}
