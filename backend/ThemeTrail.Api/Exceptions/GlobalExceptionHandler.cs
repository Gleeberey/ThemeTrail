using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ThemeTrail.Api.Middleware;

namespace ThemeTrail.Api.Exceptions;

public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id
            ?? httpContext.TraceIdentifier;

        var correlationId =
            CorrelationIdMiddleware.GetCorrelationId(httpContext);

        var statusCode = exception is BadHttpRequestException badRequest
            ? badRequest.StatusCode
            : StatusCodes.Status500InternalServerError;

        var message = statusCode >= 500
            ? "An unexpected error occurred."
            : "The request could not be processed.";

        logger.Log(
            statusCode >= 500 ? LogLevel.Error : LogLevel.Warning,
            "Request failed. ExceptionType: {ExceptionType}, " +
            "StatusCode: {StatusCode}, TraceId: {TraceId}, " +
            "CorrelationId: {CorrelationId}",
            exception.GetType().Name,
            statusCode,
            traceId,
            correlationId);

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = statusCode >= 500
                ? "Internal Server Error"
                : "Request Error",
            Detail = message
        };

        problemDetails.Extensions["traceId"] = traceId;
        problemDetails.Extensions["message"] = message;

        if (correlationId is not null)
        {
            problemDetails.Extensions["correlationId"] =
                correlationId;
        }

        httpContext.Response.StatusCode = statusCode;

        await httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);

        return true;
    }
}