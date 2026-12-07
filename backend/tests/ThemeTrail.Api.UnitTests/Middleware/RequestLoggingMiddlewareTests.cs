using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ThemeTrail.Api.Middleware;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Middleware;

public class RequestLoggingMiddlewareTests
{
    private readonly TestLogger<RequestLoggingMiddleware> _logger = new();

    [Theory]
    [InlineData(200, LogLevel.Information)]
    [InlineData(302, LogLevel.Information)]
    [InlineData(404, LogLevel.Warning)]
    [InlineData(500, LogLevel.Error)]
    public async Task InvokeAsync_LogsLevelByStatusCode(int statusCode, LogLevel expected)
    {
        var context = new DefaultHttpContext();
        var middleware = new RequestLoggingMiddleware(ctx =>
        {
            ctx.Response.StatusCode = statusCode;
            return Task.CompletedTask;
        }, _logger);

        await middleware.InvokeAsync(context);

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(expected, entry.Level);
        Assert.Contains("HTTP request completed", entry.Message);
        Assert.Contains($"StatusCode: {statusCode}", entry.Message);
    }

    [Fact]
    public async Task InvokeAsync_CallsNextAndLogsMethodAndUnmatchedRoute()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        var called = false;
        var middleware = new RequestLoggingMiddleware(_ => { called = true; return Task.CompletedTask; }, _logger);

        await middleware.InvokeAsync(context);

        Assert.True(called);
        var message = Assert.Single(_logger.Entries).Message;
        Assert.Contains("Method: POST", message);
        Assert.Contains("Route: Unmatched", message);
    }

    [Fact]
    public async Task InvokeAsync_IncludesCorrelationIdInLog()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "corr-1";
        var logging = new RequestLoggingMiddleware(_ => Task.CompletedTask, _logger);
        var pipeline = new CorrelationIdMiddleware(ctx => logging.InvokeAsync(ctx));

        await pipeline.InvokeAsync(context);

        Assert.Contains("CorrelationId: corr-1", Assert.Single(_logger.Entries).Message);
    }

    [Fact]
    public async Task InvokeAsync_NextThrows_LogsErrorAndRethrows()
    {
        var context = new DefaultHttpContext();
        var middleware = new RequestLoggingMiddleware(
            _ => throw new InvalidOperationException("secret detail"), _logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("did not complete", entry.Message);
        Assert.Contains("InvalidOperationException", entry.Message);
        Assert.DoesNotContain("secret detail", entry.Message);
    }
}
