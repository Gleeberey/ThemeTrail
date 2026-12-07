using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace ThemeTrail.Api.Middleware;

public sealed class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var startTimestamp = Stopwatch.GetTimestamp();

        var traceId = ForLog(Activity.Current?.Id
            ?? context.TraceIdentifier);

        var correlationId = ForLog(
            CorrelationIdMiddleware.GetCorrelationId(context));

        var method = ForLog(context.Request.Method);

        var route = (context.GetEndpoint() as RouteEndpoint)
            ?.RoutePattern.RawText ?? "Unmatched";

        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            var failedElapsedMs = Math.Round(
                Stopwatch.GetElapsedTime(startTimestamp)
                    .TotalMilliseconds,
                2);

            logger.LogError(
                "HTTP request did not complete. " +
                "Method: {Method}, Route: {Route}, " +
                "ElapsedMs: {ElapsedMs}, TraceId: {TraceId}, " +
                "CorrelationId: {CorrelationId}, " +
                "ExceptionType: {ExceptionType}",
                method,
                route,
                failedElapsedMs,
                traceId,
                correlationId,
                exception.GetType().Name);

            throw;
        }

        var elapsedMs = Math.Round(
            Stopwatch.GetElapsedTime(startTimestamp)
                .TotalMilliseconds,
            2);

        var statusCode = context.Response.StatusCode;

        var logLevel = statusCode switch
        {
            >= 500 => LogLevel.Error,
            >= 400 => LogLevel.Warning,
            _ => LogLevel.Information
        };

        logger.Log(
            logLevel,
            "HTTP request completed. " +
            "Method: {Method}, Route: {Route}, " +
            "StatusCode: {StatusCode}, " +
            "ElapsedMs: {ElapsedMs}, TraceId: {TraceId}, " +
            "CorrelationId: {CorrelationId}",
            method,
            route,
            statusCode,
            elapsedMs,
            traceId,
            correlationId);
    }

    /// <summary>
    /// Values that may originate from the request (method, trace and correlation ids) are validated upstream;
    /// line breaks are removed here as well so that no request can forge additional log entries.
    /// </summary>
    internal static string? ForLog(string? value)
        => value?.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);
}
