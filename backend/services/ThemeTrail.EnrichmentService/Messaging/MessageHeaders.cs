using System.Diagnostics;
using System.Globalization;
using System.Text;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.EnrichmentService.Messaging;

/// <summary>Reads and writes the ThemeTrail message headers (correlation id, attempt, W3C trace context).</summary>
public static class MessageHeaders
{
    /// <summary>Header values written by other clients arrive as UTF-8 byte arrays.</summary>
    public static string? GetString(IDictionary<string, object?>? headers, string key)
    {
        if (headers is null || !headers.TryGetValue(key, out var value)) return null;
        var text = value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string s => s,
            null => null,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Current attempt number, 1-based. A missing or malformed header means the first attempt.</summary>
    public static int GetAttempt(IDictionary<string, object?>? headers)
    {
        var text = GetString(headers, MessagingTopology.AttemptHeader);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var attempt) && attempt >= 1
            ? attempt
            : 1;
    }

    /// <summary>The incoming correlation id, or a new one when the sender did not provide it.</summary>
    public static string GetOrCreateCorrelationId(IDictionary<string, object?>? headers, string? propertyCorrelationId) =>
        GetString(headers, MessagingTopology.CorrelationIdHeader)
        ?? (string.IsNullOrWhiteSpace(propertyCorrelationId) ? Guid.NewGuid().ToString("N") : propertyCorrelationId);

    /// <summary>
    /// Headers for an outgoing message. The trace context is taken from <paramref name="activity"/>;
    /// without an active span the incoming context is passed through unchanged.
    /// </summary>
    public static Dictionary<string, object?> Build(
        string correlationId, int? attempt, Activity? activity, IDictionary<string, object?>? incoming)
    {
        var headers = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [MessagingTopology.CorrelationIdHeader] = correlationId,
        };
        if (attempt is { } value) headers[MessagingTopology.AttemptHeader] = value;

        var traceParent = activity?.Id is { Length: > 0 } id && activity.IdFormat == ActivityIdFormat.W3C
            ? id
            : GetString(incoming, MessagingTopology.TraceParentHeader);
        if (traceParent is not null)
        {
            headers[MessagingTopology.TraceParentHeader] = traceParent;
            var traceState = activity?.TraceStateString ?? GetString(incoming, MessagingTopology.TraceStateHeader);
            if (!string.IsNullOrEmpty(traceState)) headers[MessagingTopology.TraceStateHeader] = traceState;
        }
        return headers;
    }

    /// <summary>The remote parent described by the incoming <c>traceparent</c>/<c>tracestate</c> headers, if any.</summary>
    public static bool TryExtractTraceContext(IDictionary<string, object?>? headers, out ActivityContext context)
    {
        var traceParent = GetString(headers, MessagingTopology.TraceParentHeader);
        if (traceParent is not null
            && ActivityContext.TryParse(traceParent, GetString(headers, MessagingTopology.TraceStateHeader), true, out context))
        {
            return true;
        }
        context = default;
        return false;
    }
}
