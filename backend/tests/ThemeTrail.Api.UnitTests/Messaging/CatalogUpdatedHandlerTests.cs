using System.Diagnostics;
using System.Text.Json;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.UnitTests.Support;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.UnitTests.Messaging;

public class CatalogUpdatedHandlerTests
{
    private readonly ICatalogCache _cache = Substitute.For<ICatalogCache>();
    private readonly TestLogger<CatalogUpdatedHandler> _logger = new();
    private readonly CatalogUpdatedHandler _handler;

    public CatalogUpdatedHandlerTests() => _handler = new CatalogUpdatedHandler(_cache, _logger);

    private static byte[] Body(int cityId = 4, Guid? messageId = null)
        => JsonSerializer.SerializeToUtf8Bytes(
            new CatalogUpdated(messageId ?? Guid.NewGuid(), Guid.NewGuid(), cityId, 2, 5, DateTimeOffset.UtcNow),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static Dictionary<string, object?> Attempt(int attempt)
        => new() { [MessagingTopology.AttemptHeader] = attempt.ToString() };

    [Fact]
    public async Task ValidMessage_InvalidatesTheCity_AndIsAcked()
    {
        var result = await _handler.HandleAsync(Body(4), null, CancellationToken.None);

        Assert.Equal(Disposition.Ack, result);
        await _cache.Received(1).InvalidateCityAsync(4, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DuplicateDelivery_IsHarmless()
    {
        var body = Body(4, Guid.NewGuid());

        Assert.Equal(Disposition.Ack, await _handler.HandleAsync(body, null, CancellationToken.None));
        Assert.Equal(Disposition.Ack, await _handler.HandleAsync(body, null, CancellationToken.None));
        await _cache.Received(2).InvalidateCityAsync(4, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"cityId\":0,\"messageId\":\"3f2504e0-4f89-41d3-9a0c-0305e82c3301\"}")]
    [InlineData("{\"cityId\":3,\"messageId\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"cityId\":\"x\"}")]
    public async Task MalformedMessage_GoesToTheDeadLetterQueue_WithoutTouchingTheCache(string body)
    {
        var result = await _handler.HandleAsync(System.Text.Encoding.UTF8.GetBytes(body), null, CancellationToken.None);

        Assert.Equal(Disposition.DeadLetter, result);
        await _cache.DidNotReceiveWithAnyArgs().InvalidateCityAsync(default, default);
    }

    [Theory]
    [InlineData(1, Disposition.Retry)]
    [InlineData(2, Disposition.Retry)]
    [InlineData(MessagingTopology.MaxAttempts, Disposition.DeadLetter)]
    public async Task RedisFailure_RetriesUntilMaxAttempts_ThenDeadLetters(int attempt, Disposition expected)
    {
        _cache.InvalidateCityAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("redis down"));

        var result = await _handler.HandleAsync(Body(), Attempt(attempt), CancellationToken.None);

        Assert.Equal(expected, result);
        Assert.Contains(_logger.Entries, e => e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        _cache.InvalidateCityAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => _handler.HandleAsync(Body(), null, CancellationToken.None));
    }

    [Fact]
    public async Task ProcessingContinuesTheProducersTrace()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        ActivityContext? seenParent = null;
        listener.ActivityStarted = activity => seenParent = new ActivityContext(activity.TraceId, activity.ParentSpanId, ActivityTraceFlags.Recorded);
        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();
        var headers = new Dictionary<string, object?>
        {
            [MessagingTopology.TraceParentHeader] = $"00-{traceId}-{spanId}-01",
            [MessagingTopology.CorrelationIdHeader] = "corr-1"
        };

        await _handler.HandleAsync(Body(), headers, CancellationToken.None);

        Assert.Equal(traceId, seenParent!.Value.TraceId);
        Assert.Equal(spanId, seenParent.Value.SpanId);
    }

    [Fact]
    public async Task ConsumerDeclaresNothingWhenMessagingIsDisabled_PublisherReportsFailure()
    {
        var publisher = new DisabledCatalogRefreshPublisher();

        Assert.False(publisher.IsEnabled);
        await Assert.ThrowsAsync<MessagePublishException>(() => publisher.PublishRefreshAsync(1, null, CancellationToken.None));
        Assert.False(MessagingExtensions.IsEnabled(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));
    }
}
