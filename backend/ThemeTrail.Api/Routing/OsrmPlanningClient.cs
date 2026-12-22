using System.Text.Json;

namespace ThemeTrail.Api.Routing;

/// <summary>Walking times and distances between points, in seconds and meters (null: not reachable).</summary>
public sealed record TravelMatrix(double?[][] Seconds, double?[][] Meters);

/// <summary>
/// Walking routes that start at the user's start point. Unlike <see cref="IRoutingProvider"/>, the
/// implementation must not write the coordinates to logs or traces.
/// </summary>
public interface ITravelPlanningProvider
{
    /// <summary>Walking route through the points, in this order.</summary>
    /// <exception cref="RoutingUnavailableException">The provider failed.</exception>
    /// <exception cref="NoRouteFoundException">The points cannot be connected on foot.</exception>
    Task<ProviderRoute> GetWalkingRouteAsync(IReadOnlyList<RoutingStop> points, CancellationToken cancellationToken);
}

/// <summary>
/// FOSSGIS OSRM foot <c>route</c> service for the route planner. Requests go through the same
/// one-request-per-second gate as the directions. Its HttpClient has no request loggers and its trace spans
/// carry no coordinates, because the first point is the user's start (which may be their own location).
/// <para>
/// The <c>table</c> service (a matrix of walking times) was measured on the same servers and answered in 7 to 9
/// seconds, against about 0.1 s for <c>route</c>, so the planner orders the places on an estimate from
/// coordinates and takes the walking times from a real route.
/// </para>
/// </summary>
public sealed class OsrmPlanningClient(
    HttpClient http,
    RoutingRequestGate gate,
    ILogger<OsrmPlanningClient> logger) : ITravelPlanningProvider
{
    /// <summary>Request option that tells the tracing instrumentation to drop the URL path and query.</summary>
    public static readonly HttpRequestOptionsKey<bool> RedactUrl = new("ThemeTrail.RedactUrl");

    /// <summary>What remains of the URL path in a trace span.</summary>
    public const string RedactedPath = "routed-foot/[redacted]";

    public async Task<ProviderRoute> GetWalkingRouteAsync(
        IReadOnlyList<RoutingStop> points, CancellationToken cancellationToken)
    {
        if (points.Count < 2) throw new ArgumentException("At least two points are required.", nameof(points));

        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(http.Timeout);

        try
        {
            using var slot = await gate.EnterAsync(requestTimeout.Token);
            using var request = new HttpRequestMessage(
                HttpMethod.Get, OsrmRoutingClient.BuildRequestUri(TravelMode.Walking, points));
            request.Options.Set(RedactUrl, true);
            using var response = await http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);

            await using var stream = await response.Content.ReadAsStreamAsync(requestTimeout.Token);
            using var document = await ParseOrNullAsync(stream, requestTimeout.Token);

            var code = document?.RootElement.TryGetProperty("code", out var c) == true ? c.GetString() : null;
            if (code is "NoRoute" or "NoSegment")
                throw new NoRouteFoundException("No walking route connects these points.");

            if (!response.IsSuccessStatusCode || document is null)
            {
                logger.LogWarning("Planning route request answered {StatusCode}", (int)response.StatusCode);
                throw new RoutingUnavailableException($"The routing provider answered {(int)response.StatusCode}.");
            }

            return OsrmRoutingClient.Parse(document.RootElement, points.Count);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Planning route request timed out after {TimeoutSeconds} s", http.Timeout.TotalSeconds);
            throw new RoutingUnavailableException("The routing provider did not answer in time.", ex);
        }
        catch (HttpRequestException ex)
        {
            // The exception message can contain the URL, so only its type is logged.
            logger.LogWarning("Planning route request failed: {ErrorType}", ex.GetType().Name);
            throw new RoutingUnavailableException("The routing provider is unreachable.", ex);
        }
    }

    private static async Task<JsonDocument?> ParseOrNullAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            // Error pages are not always JSON; the caller reports the status code.
            return null;
        }
    }
}
