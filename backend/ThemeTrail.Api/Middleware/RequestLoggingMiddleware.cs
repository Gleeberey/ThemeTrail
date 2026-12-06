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

        var traceId = Activity.Current?.Id
            ?? context.TraceIdentifier;

        var correlationId =
            CorrelationIdMiddleware.GetCorrelationId(context);

        var method = context.Request.Method;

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
}