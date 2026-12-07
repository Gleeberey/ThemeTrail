using System.Diagnostics;
using System.Text;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.EnrichmentService.Messaging;
using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Tests;

public class RetryPolicyTests
{
    [Theory]
    [InlineData(1, FailureAction.Retry)]
    [InlineData(2, FailureAction.Retry)]
    [InlineData(3, FailureAction.DeadLetter)]
    [InlineData(4, FailureAction.DeadLetter)]
    public void Transient_failures_are_retried_until_the_attempt_limit(int attempt, FailureAction expected) =>
        Assert.Equal(expected, RetryPolicy.Decide(attempt, MessagingTopology.MaxAttempts, new HttpRequestException("boom")));

    [Fact]
    public void Permanent_failures_are_never_retried() =>
        Assert.Equal(FailureAction.DeadLetter, RetryPolicy.Decide(1, 3, new PermanentFailureException("poison")));

    [Fact]
    public void Backoff_grows_with_the_attempt_number()
    {
        var delay = TimeSpan.FromSeconds(2);
        Assert.Equal(TimeSpan.FromSeconds(2), RetryPolicy.Backoff(1, delay));
        Assert.Equal(TimeSpan.FromSeconds(6), RetryPolicy.Backoff(3, delay));
        Assert.Equal(TimeSpan.FromSeconds(2), RetryPolicy.Backoff(0, delay));
    }

    [Fact]
    public void A_zero_backoff_means_no_pause() =>
        Assert.Equal(TimeSpan.Zero, RetryPolicy.Backoff(2, TimeSpan.Zero));
}

public class MessageParserTests
{
    private static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void A_valid_camel_case_command_is_parsed()
    {
        var id = Guid.NewGuid();
        var command = MessageParser.ParseCommand(
            Bytes($$"""{"messageId":"{{id}}","cityId":7,"requestedAtUtc":"2026-12-07T10:00:00+00:00"}"""));
        Assert.Equal(id, command.MessageId);
        Assert.Equal(7, command.CityId);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"messageId":"00000000-0000-0000-0000-000000000000","cityId":1,"requestedAtUtc":"2026-12-07T10:00:00Z"}""")]
    [InlineData("""{"messageId":"6f1c2c0a-1c55-4c43-9c2c-0d3a1d8f0a11","cityId":0,"requestedAtUtc":"2026-12-07T10:00:00Z"}""")]
    [InlineData("""{"messageId":"6f1c2c0a-1c55-4c43-9c2c-0d3a1d8f0a11","cityId":"x","requestedAtUtc":"2026-12-07T10:00:00Z"}""")]
    public void A_poison_body_is_a_permanent_failure(string body) =>
        Assert.Throws<PermanentFailureException>(() => MessageParser.ParseCommand(Bytes(body)));

    [Fact]
    public void Events_are_serialised_as_camel_case()
    {
        var json = Encoding.UTF8.GetString(MessageParser.Serialize(
            new CatalogUpdated(Guid.Empty, Guid.Empty, 3, 1, 2, DateTimeOffset.UnixEpoch)));
        Assert.Contains("\"cityId\":3", json);
        Assert.Contains("\"causationId\"", json);
    }
}

public class MessageHeadersTests
{
    private const string TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    [Fact]
    public void String_headers_are_read_from_byte_arrays_and_strings()
    {
        var headers = new Dictionary<string, object?>
        {
            ["a"] = Encoding.UTF8.GetBytes("bytes"),
            ["b"] = "text",
            ["c"] = 5,
            ["d"] = " ",
            ["e"] = null,
        };
        Assert.Equal("bytes", MessageHeaders.GetString(headers, "a"));
        Assert.Equal("text", MessageHeaders.GetString(headers, "b"));
        Assert.Equal("5", MessageHeaders.GetString(headers, "c"));
        Assert.Null(MessageHeaders.GetString(headers, "d"));
        Assert.Null(MessageHeaders.GetString(headers, "e"));
        Assert.Null(MessageHeaders.GetString(headers, "missing"));
        Assert.Null(MessageHeaders.GetString(null, "a"));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(2, 2)]
    [InlineData("3", 3)]
    [InlineData("garbage", 1)]
    [InlineData(0, 1)]
    [InlineData(-4, 1)]
    public void The_attempt_defaults_to_one_and_ignores_malformed_values(object? value, int expected)
    {
        var headers = new Dictionary<string, object?>();
        if (value is not null) headers[MessagingTopology.AttemptHeader] = value is string s ? Encoding.UTF8.GetBytes(s) : value;
        Assert.Equal(expected, MessageHeaders.GetAttempt(headers));
    }

    [Fact]
    public void The_correlation_id_is_taken_from_the_header_then_the_property_then_generated()
    {
        var headers = new Dictionary<string, object?> { [MessagingTopology.CorrelationIdHeader] = "from-header" };
        Assert.Equal("from-header", MessageHeaders.GetOrCreateCorrelationId(headers, "from-property"));
        Assert.Equal("from-property", MessageHeaders.GetOrCreateCorrelationId(null, "from-property"));
        Assert.Equal(32, MessageHeaders.GetOrCreateCorrelationId(null, null).Length);
    }

    [Fact]
    public void The_incoming_trace_context_is_passed_through_without_an_active_span()
    {
        var incoming = new Dictionary<string, object?>
        {
            [MessagingTopology.TraceParentHeader] = Encoding.UTF8.GetBytes(TraceParent),
            [MessagingTopology.TraceStateHeader] = "vendor=1",
        };

        var headers = MessageHeaders.Build("corr", 2, activity: null, incoming);

        Assert.Equal("corr", headers[MessagingTopology.CorrelationIdHeader]);
        Assert.Equal(2, headers[MessagingTopology.AttemptHeader]);
        Assert.Equal(TraceParent, headers[MessagingTopology.TraceParentHeader]);
        Assert.Equal("vendor=1", headers[MessagingTopology.TraceStateHeader]);
    }

    [Fact]
    public void No_trace_headers_are_written_when_there_is_no_context()
    {
        var headers = MessageHeaders.Build("corr", null, null, null);
        Assert.Single(headers);
    }

    [Fact]
    public void The_active_span_is_injected_and_extracted_as_the_parent()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Telemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);

        var incoming = new Dictionary<string, object?> { [MessagingTopology.TraceParentHeader] = TraceParent };
        Assert.True(MessageHeaders.TryExtractTraceContext(incoming, out var parent));
        using var span = Telemetry.ActivitySource.StartActivity("test", ActivityKind.Consumer, parent);
        Assert.NotNull(span);
        span.TraceStateString = "k=v";

        var outgoing = MessageHeaders.Build("corr", null, span, incoming);

        var traceParent = Assert.IsType<string>(outgoing[MessagingTopology.TraceParentHeader]);
        Assert.Equal(span.Id, traceParent);
        Assert.Contains("0af7651916cd43dd8448eb211c80319c", traceParent);
        Assert.Equal("k=v", outgoing[MessagingTopology.TraceStateHeader]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("garbage")]
    public void A_missing_or_malformed_traceparent_yields_no_context(string? value)
    {
        var headers = new Dictionary<string, object?>();
        if (value is not null) headers[MessagingTopology.TraceParentHeader] = value;
        Assert.False(MessageHeaders.TryExtractTraceContext(headers, out _));
    }
}
