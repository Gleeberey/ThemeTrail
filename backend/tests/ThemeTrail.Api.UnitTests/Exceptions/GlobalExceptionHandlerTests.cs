using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ThemeTrail.Api.Exceptions;
using ThemeTrail.Api.Middleware;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Exceptions;

public class GlobalExceptionHandlerTests
{
    private readonly TestLogger<GlobalExceptionHandler> _logger = new();

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static JsonElement ReadBody(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        return JsonDocument.Parse(context.Response.Body).RootElement.Clone();
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledException_Returns500ProblemJsonWithoutLeakingMessage()
    {
        var context = CreateContext();
        var handler = new GlobalExceptionHandler(_logger);

        var handled = await handler.TryHandleAsync(
            context, new InvalidOperationException("db password is hunter2"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(500, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        var body = ReadBody(context);
        Assert.Equal(500, body.GetProperty("status").GetInt32());
        Assert.Equal("Internal Server Error", body.GetProperty("title").GetString());
        Assert.Equal("An unexpected error occurred.", body.GetProperty("detail").GetString());
        Assert.Equal("An unexpected error occurred.", body.GetProperty("message").GetString());
        Assert.True(body.TryGetProperty("traceId", out _));
        Assert.DoesNotContain("hunter2", body.GetRawText());
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("hunter2"));
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledException_LogsError()
    {
        var context = CreateContext();

        await new GlobalExceptionHandler(_logger).TryHandleAsync(
            context, new Exception("x"), CancellationToken.None);

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("StatusCode: 500", entry.Message);
    }

    [Fact]
    public async Task TryHandleAsync_BadHttpRequest413_KeepsStatusAndLogsWarning()
    {
        var context = CreateContext();
        var exception = new BadHttpRequestException("Request body too large.", 413);

        var handled = await new GlobalExceptionHandler(_logger).TryHandleAsync(
            context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(413, context.Response.StatusCode);
        var body = ReadBody(context);
        Assert.Equal(413, body.GetProperty("status").GetInt32());
        Assert.Equal("Request Error", body.GetProperty("title").GetString());
        Assert.Equal("The request could not be processed.", body.GetProperty("detail").GetString());
        Assert.DoesNotContain("too large", body.GetRawText());
        Assert.Equal(LogLevel.Warning, Assert.Single(_logger.Entries).Level);
    }

    [Fact]
    public async Task TryHandleAsync_WithCorrelationId_IncludesItInBody()
    {
        var context = CreateContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "corr-42";
        var middleware = new CorrelationIdMiddleware(async ctx =>
            await new GlobalExceptionHandler(_logger)
                .TryHandleAsync(ctx, new Exception(), CancellationToken.None));

        await middleware.InvokeAsync(context);

        Assert.Equal("corr-42", ReadBody(context).GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_WithoutCorrelationId_OmitsProperty()
    {
        var context = CreateContext();

        await new GlobalExceptionHandler(_logger).TryHandleAsync(
            context, new Exception(), CancellationToken.None);

        Assert.False(ReadBody(context).TryGetProperty("correlationId", out _));
    }
}
