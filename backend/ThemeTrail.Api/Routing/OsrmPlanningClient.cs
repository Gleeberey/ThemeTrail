using System.Globalization;
using System.Text.Json;

namespace ThemeTrail.Api.Routing;

/// <summary>Walking times and distances between points, in seconds and meters (null: not reachable).</summary>
public sealed record TravelMatrix(double?[][] Seconds, double?[][] Meters);

/// <summary>
/// Walking requests that contain the user's start point. Unlike <see cref="IRoutingProvider"/>, the
/// implementation must not write the coordinates to logs or traces.
/// </summary>
public interface ITravelPlanningProvider
{
    /// <summary>
    /// Walking matrix between the points. With <paramref name="firstRowOnly"/> only the times from the first
    /// point to every point are computed (one row).
    /// </summary>
    /// <exception cref="RoutingUnavailableException">The provider failed.</exception>
    Task<TravelMatrix> GetWalkingMatrixAsync(
        IReadOnlyList<RoutingStop> points, bool firstRowOnly, CancellationToken cancellationToken);

    /// <summary>Walking route through the points, in this order.</summary>
    /// <exception cref="RoutingUnavailableException">The provider failed.</exception>
    /// <exception cref="NoRouteFoundException">The points cannot be connected on foot.</exception>
    Task<ProviderRoute> GetWalkingRouteAsync(IReadOnlyList<RoutingStop> points, CancellationToken cancellationToken);
}

/// <summary>
/// FOSSGIS OSRM foot profile for the route planner: the <c>table</c> service (matrix of walking times) and the
/// <c>route</c> service (the line on the map). Requests go through the same one-request-per-second gate as the
/// directions. Its HttpClient has no request loggers and its trace spans carry no coordinates, because the
/// first point is the user's start (which may be their own location).
/// </summary>
public sealed class OsrmPlanningClient(
    HttpClient http,
    RoutingRequestGate gate,
    ILogger<OsrmPlanningClient> logger) : ITravelPlanningProvider
{
    /// <summary>Request option that tells the tracing instrumentation to drop the URL path and query.</summary>
    public static readonly HttpRequestOptionsKey<bool> RedactUrl = new("ThemeTrail.RedactUrl");

    public const string TablePath = "routed-foot/table/v1/foot/";

    public static string BuildTableUri(IReadOnlyList<RoutingStop> points, bool firstRowOnly) =>
        $"{TablePath}{Coordinates(points)}?annotations=duration,distance{(firstRowOnly ? "&sources=0" : string.Empty)}";

    private static string Coordinates(IReadOnlyList<RoutingStop> points) =>
        string.Join(';', points.Select(p =>
            string.Create(CultureInfo.InvariantCulture, $"{p.Longitude:0.######},{p.Latitude:0.######}")));

    public async Task<TravelMatrix> GetWalkingMatrixAsync(
        IReadOnlyList<RoutingStop> points, bool firstRowOnly, CancellationToken cancellationToken)
    {
        if (points.Count < 2) throw new ArgumentException("At least two points are required.", nameof(points));
        using var document = await SendAsync(BuildTableUri(points, firstRowOnly), "table", cancellationToken);
        return ParseTable(document.RootElement, firstRowOnly ? 1 : points.Count, points.Count);
    }

    public async Task<ProviderRoute> GetWalkingRouteAsync(
        IReadOnlyList<RoutingStop> points, CancellationToken cancellationToken)
    {
        if (points.Count < 2) throw new ArgumentException("At least two points are required.", nameof(points));
        using var document = await SendAsync(
            OsrmRoutingClient.BuildRequestUri(TravelMode.Walking, points), "route", cancellationToken);
        var code = document.RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
        if (code is "NoRoute" or "NoSegment") throw new NoRouteFoundException("No walking route connects these points.");
        return OsrmRoutingClient.Parse(document.RootElement, points.Count);
    }

    private async Task<JsonDocument> SendAsync(string uri, string service, CancellationToken cancellationToken)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(http.Timeout);

        try
        {
            using var slot = await gate.EnterAsync(requestTimeout.Token);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Options.Set(RedactUrl, true);
            using var response = await http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);

            await using var stream = await response.Content.ReadAsStreamAsync(requestTimeout.Token);
            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(stream, cancellationToken: requestTimeout.Token);
            }
            catch (JsonException ex)
            {
                logger.LogWarning("Planning {Service} request answered {StatusCode} without JSON",
                    service, (int)response.StatusCode);
                throw new RoutingUnavailableException("The routing provider returned an invalid response.", ex);
            }

            var code = document.RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
            if (response.IsSuccessStatusCode || code is "NoRoute" or "NoSegment") return document;

            document.Dispose();
            logger.LogWarning("Planning {Service} request answered {StatusCode}", service, (int)response.StatusCode);
            throw new RoutingUnavailableException($"The routing provider answered {(int)response.StatusCode}.");
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Planning {Service} request timed out after {TimeoutSeconds} s",
                service, http.Timeout.TotalSeconds);
            throw new RoutingUnavailableException("The routing provider did not answer in time.", ex);
        }
        catch (HttpRequestException ex)
        {
            // The exception message can contain the URL, so only its type is logged.
            logger.LogWarning("Planning {Service} request failed: {ErrorType}", service, ex.GetType().Name);
            throw new RoutingUnavailableException("The routing provider is unreachable.", ex);
        }
    }

    /// <summary>Validates and converts an OSRM table response.</summary>
    /// <exception cref="RoutingUnavailableException">The payload is not a usable matrix.</exception>
    public static TravelMatrix ParseTable(JsonElement root, int rows, int columns)
    {
        try
        {
            var code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
            if (code != "Ok") throw new FormatException($"code '{code ?? "(none)"}'");

            var seconds = ReadMatrix(root.GetProperty("durations"), rows, columns);
            var meters = ReadMatrix(root.GetProperty("distances"), rows, columns);
            return new TravelMatrix(seconds, meters);
        }
        catch (Exception ex) when (ex is FormatException or KeyNotFoundException or InvalidOperationException
                                       or IndexOutOfRangeException)
        {
            throw new RoutingUnavailableException($"The routing provider returned an unusable matrix ({ex.Message}).", ex);
        }
    }

    private static double?[][] ReadMatrix(JsonElement matrix, int rows, int columns)
    {
        var result = matrix.EnumerateArray()
            .Select(row => row.EnumerateArray()
                .Select(cell => cell.ValueKind == JsonValueKind.Null ? (double?)null : cell.GetDouble())
                .ToArray())
            .ToArray();
        if (result.Length != rows || result.Any(row => row.Length != columns))
            throw new FormatException("matrix size does not match the points");
        if (result.Any(row => row.Any(v => v is { } x && (!double.IsFinite(x) || x < 0))))
            throw new FormatException("matrix value out of range");
        return result;
    }
}
