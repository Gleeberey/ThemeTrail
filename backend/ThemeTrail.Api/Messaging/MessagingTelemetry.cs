using System.Diagnostics;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.Messaging;

/// <summary>Trace and header propagation through RabbitMQ messages (W3C trace context).</summary>
public static class MessagingTelemetry
{
    public const string SourceName = "ThemeTrail.Api.Messaging";

    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>Writes traceparent/tracestate of <paramref name="activity"/> into message headers.</summary>
    public static void InjectTraceContext(Activity? activity, IDictionary<string, object?> headers)
    {
        if (activity is null || string.IsNullOrEmpty(activity.Id) || activity.IdFormat != ActivityIdFormat.W3C)
        {
            return;
        }

        headers[MessagingTopology.TraceParentHeader] = activity.Id;
        if (!string.IsNullOrEmpty(activity.TraceStateString))
        {
            headers[MessagingTopology.TraceStateHeader] = activity.TraceStateString;
        }
    }

    /// <summary>Reads the parent trace context from message headers; false when absent or invalid.</summary>
    public static bool TryExtractTraceContext(IDictionary<string, object?>? headers, out ActivityContext context)
    {
        context = default;
        var traceParent = GetHeader(headers, MessagingTopology.TraceParentHeader);
        if (traceParent is null)
        {
            return false;
        }

        return ActivityContext.TryParse(
            traceParent, GetHeader(headers, MessagingTopology.TraceStateHeader), isRemote: true, out context);
    }

    /// <summary>Header values arrive as byte[] (long strings) from RabbitMQ.Client.</summary>
    public static string? GetHeader(IDictionary<string, object?>? headers, string name)
    {
        if (headers is null || !headers.TryGetValue(name, out var value))
        {
            return null;
        }

        return value switch
        {
            string text => text,
            byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
            ReadOnlyMemory<byte> memory => System.Text.Encoding.UTF8.GetString(memory.Span),
            null => null,
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
        };
    }

    public static int GetAttempt(IDictionary<string, object?>? headers)
    {
        if (headers is not null
            && int.TryParse(GetHeader(headers, MessagingTopology.AttemptHeader), out var attempt)
            && attempt > 0)
        {
            return attempt;
        }

        return 1;
    }
}
