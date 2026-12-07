using System.Diagnostics;
using System.Text;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.UnitTests.Messaging;

public class MessagingTelemetryTests
{
    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    [Fact]
    public void Inject_WritesTraceparentAndTracestate_AndExtractReadsThemBack()
    {
        using var listener = Listen();
        using var activity = MessagingTelemetry.Source.StartActivity("test", ActivityKind.Producer)!;
        activity.TraceStateString = "vendor=value";
        var headers = new Dictionary<string, object?>();

        MessagingTelemetry.InjectTraceContext(activity, headers);

        Assert.Equal(activity.Id, headers[MessagingTopology.TraceParentHeader]);
        Assert.Equal("vendor=value", headers[MessagingTopology.TraceStateHeader]);

        // RabbitMQ returns string headers as byte[].
        var received = headers.ToDictionary(h => h.Key, h => (object?)Encoding.UTF8.GetBytes((string)h.Value!));
        Assert.True(MessagingTelemetry.TryExtractTraceContext(received, out var context));
        Assert.Equal(activity.TraceId, context.TraceId);
        Assert.Equal(activity.SpanId, context.SpanId);
        Assert.Equal("vendor=value", context.TraceState);
        Assert.True(context.IsRemote);
    }

    [Fact]
    public void Inject_WithoutActivity_AddsNothing()
    {
        var headers = new Dictionary<string, object?>();

        MessagingTelemetry.InjectTraceContext(null, headers);

        Assert.Empty(headers);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("garbage")]
    public void Extract_ReturnsFalse_ForMissingOrInvalidTraceparent(string? traceParent)
    {
        var headers = traceParent is null ? null : new Dictionary<string, object?> { ["traceparent"] = traceParent };

        Assert.False(MessagingTelemetry.TryExtractTraceContext(headers, out _));
    }

    [Fact]
    public void GetHeader_DecodesStringBytesAndMemory_AndToleratesMissing()
    {
        var headers = new Dictionary<string, object?>
        {
            ["a"] = "text",
            ["b"] = Encoding.UTF8.GetBytes("bytes"),
            ["c"] = new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes("memory")),
            ["d"] = 42,
            ["e"] = null
        };

        Assert.Equal("text", MessagingTelemetry.GetHeader(headers, "a"));
        Assert.Equal("bytes", MessagingTelemetry.GetHeader(headers, "b"));
        Assert.Equal("memory", MessagingTelemetry.GetHeader(headers, "c"));
        Assert.Equal("42", MessagingTelemetry.GetHeader(headers, "d"));
        Assert.Null(MessagingTelemetry.GetHeader(headers, "e"));
        Assert.Null(MessagingTelemetry.GetHeader(headers, "missing"));
        Assert.Null(MessagingTelemetry.GetHeader(null, "a"));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("0", 1)]
    [InlineData("abc", 1)]
    [InlineData("2", 2)]
    public void GetAttempt_DefaultsToOne(string? value, int expected)
    {
        var headers = value is null ? null : new Dictionary<string, object?> { [MessagingTopology.AttemptHeader] = Encoding.UTF8.GetBytes(value) };

        Assert.Equal(expected, MessagingTelemetry.GetAttempt(headers));
    }
}
