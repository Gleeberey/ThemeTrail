using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;
using ThemeTrail.Api.Middleware;

namespace ThemeTrail.Api.UnitTests.Middleware;

public class CorrelationIdMiddlewareTests
{
    private sealed class CallbackResponseFeature : IHttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted { get; private set; }
        public void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));
        public void OnCompleted(Func<object, Task> callback, object state) { }

        public async Task FireOnStartingAsync()
        {
            HasStarted = true;
            foreach (var (callback, state) in Enumerable.Reverse(_starting))
                await callback(state);
        }
    }

    private static async Task<(DefaultHttpContext Context, string? Seen, CallbackResponseFeature Feature)> RunAsync(
        Action<IHeaderDictionary> configureHeaders)
    {
        var context = new DefaultHttpContext();
        var feature = new CallbackResponseFeature();
        context.Features.Set<IHttpResponseFeature>(feature);
        configureHeaders(context.Request.Headers);
        string? seen = null;
        var middleware = new CorrelationIdMiddleware(ctx =>
        {
            seen = CorrelationIdMiddleware.GetCorrelationId(ctx);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        await feature.FireOnStartingAsync();
        return (context, seen, feature);
    }

    [Fact]
    public async Task InvokeAsync_ValidHeader_IsEchoedAndStored()
    {
        var (context, seen, feature) = await RunAsync(h => h[CorrelationIdMiddleware.HeaderName] = "abc-123_XYZ");

        Assert.Equal("abc-123_XYZ", seen);
        Assert.Equal("abc-123_XYZ", feature.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal("abc-123_XYZ", CorrelationIdMiddleware.GetCorrelationId(context));
    }

    [Fact]
    public async Task InvokeAsync_NoHeader_GeneratesThirtyTwoHexId()
    {
        var (_, seen, feature) = await RunAsync(_ => { });

        AssertGenerated(seen);
        Assert.Equal(seen, feature.Headers[CorrelationIdMiddleware.HeaderName].ToString());
    }

    [Theory]
    [InlineData("bad id")]
    [InlineData("bad/id")]
    [InlineData("idЖ")]
    [InlineData("")]
    public async Task InvokeAsync_InvalidCharacters_GeneratesNewId(string header)
    {
        var (_, seen, _) = await RunAsync(h => h[CorrelationIdMiddleware.HeaderName] = header);

        AssertGenerated(seen);
    }

    [Fact]
    public async Task InvokeAsync_HeaderLongerThan64_GeneratesNewId()
    {
        var (_, seen, _) = await RunAsync(h => h[CorrelationIdMiddleware.HeaderName] = new string('a', 65));

        AssertGenerated(seen);
    }

    [Fact]
    public async Task InvokeAsync_HeaderOfExactly64_IsAccepted()
    {
        var id = new string('a', 64);

        var (_, seen, _) = await RunAsync(h => h[CorrelationIdMiddleware.HeaderName] = id);

        Assert.Equal(id, seen);
    }

    [Fact]
    public async Task InvokeAsync_TwoHeaderValues_GeneratesNewId()
    {
        var (_, seen, _) = await RunAsync(h =>
            h[CorrelationIdMiddleware.HeaderName] = new StringValues(["one", "two"]));

        AssertGenerated(seen);
    }

    [Fact]
    public void GetCorrelationId_NotSet_ReturnsNull()
    {
        Assert.Null(CorrelationIdMiddleware.GetCorrelationId(new DefaultHttpContext()));
    }

    private static void AssertGenerated(string? id)
    {
        Assert.NotNull(id);
        Assert.Equal(32, id.Length);
        Assert.Matches("^[0-9a-f]{32}$", id);
    }
}
