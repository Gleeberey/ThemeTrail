using System.Net;

namespace ThemeTrail.DataImporter.Http;

/// <summary>
/// Retries throttled (429) and transient server failures with exponential backoff,
/// honouring Retry-After. Requests are cloned because an HttpRequestMessage cannot be sent twice.
/// </summary>
public sealed class RetryHandler : DelegatingHandler
{
    private readonly int _maxRetries;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public RetryHandler(
        HttpMessageHandler inner,
        int maxRetries = 5,
        Func<TimeSpan, CancellationToken, Task>? delay = null) : base(inner)
    {
        _maxRetries = maxRetries;
        _delay = delay ?? Task.Delay;
    }

    public static bool IsTransient(HttpStatusCode status) =>
        status == HttpStatusCode.TooManyRequests
        || status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    public static TimeSpan ComputeDelay(int attempt, HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta) return Min(delta);
        if (retryAfter?.Date is { } date) return Min(date - DateTimeOffset.UtcNow);
        return Min(TimeSpan.FromSeconds(Math.Pow(2, attempt)));

        static TimeSpan Min(TimeSpan value) =>
            value < TimeSpan.Zero ? TimeSpan.Zero : value > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : value;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var clone = Clone(request);
            var response = await base.SendAsync(clone, cancellationToken);
            if (!IsTransient(response.StatusCode) || attempt >= _maxRetries) return response;

            var wait = ComputeDelay(attempt, response);
            response.Dispose();
            await _delay(wait, cancellationToken);
        }
    }

    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers) clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return clone;
    }
}
