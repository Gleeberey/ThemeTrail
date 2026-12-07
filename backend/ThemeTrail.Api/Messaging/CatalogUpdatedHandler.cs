using System.Diagnostics;
using System.Text.Json;
using ThemeTrail.Api.Caching;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.Messaging;

/// <summary>What the consumer must do with a delivery.</summary>
public enum Disposition
{
    /// <summary>Processed (or a harmless duplicate): acknowledge.</summary>
    Ack,

    /// <summary>Malformed, or out of attempts: reject without requeue, so it goes to the dead-letter queue.</summary>
    DeadLetter,

    /// <summary>Temporary failure: publish again with an incremented attempt counter, then acknowledge.</summary>
    Retry
}

/// <summary>
/// Business logic of the CatalogUpdated consumer, independent of the RabbitMQ client so that it can be
/// tested with substitutes. Invalidating a city is naturally idempotent, so redelivered or duplicate
/// events are harmless.
/// </summary>
public sealed class CatalogUpdatedHandler(ICatalogCache cache, ILogger<CatalogUpdatedHandler> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Disposition> HandleAsync(
        ReadOnlyMemory<byte> body,
        IDictionary<string, object?>? headers,
        CancellationToken cancellationToken)
    {
        var correlationId = MessagingTelemetry.GetHeader(headers, MessagingTopology.CorrelationIdHeader);
        var attempt = MessagingTelemetry.GetAttempt(headers);

        using var activity = StartActivity(headers);
        using var scope = logger.BeginScope(new Dictionary<string, object?> { ["CorrelationId"] = correlationId });

        var message = Parse(body.Span);
        if (message is null)
        {
            logger.LogWarning("Dropping malformed CatalogUpdated message to the dead-letter queue.");
            return Disposition.DeadLetter;
        }

        try
        {
            await cache.InvalidateCityAsync(message.CityId, cancellationToken);
            logger.LogInformation(
                "CatalogUpdated {MessageId} (cause {CausationId}): invalidated cache of city {CityId}.",
                message.MessageId, message.CausationId, message.CityId);
            return Disposition.Ack;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            if (attempt >= MessagingTopology.MaxAttempts)
            {
                logger.LogError(ex,
                    "CatalogUpdated {MessageId}: cache invalidation failed on attempt {Attempt}; dead-lettering.",
                    message.MessageId, attempt);
                return Disposition.DeadLetter;
            }

            logger.LogWarning(ex,
                "CatalogUpdated {MessageId}: cache invalidation failed on attempt {Attempt}; will retry.",
                message.MessageId, attempt);
            return Disposition.Retry;
        }
    }

    private static CatalogUpdated? Parse(ReadOnlySpan<byte> body)
    {
        try
        {
            var message = JsonSerializer.Deserialize<CatalogUpdated>(body, Json);
            return message is { CityId: > 0 } && message.MessageId != Guid.Empty ? message : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Activity? StartActivity(IDictionary<string, object?>? headers)
        => MessagingTelemetry.TryExtractTraceContext(headers, out var parent)
            ? MessagingTelemetry.Source.StartActivity(
                "catalog.updated process", ActivityKind.Consumer, parent)
            : MessagingTelemetry.Source.StartActivity(
                "catalog.updated process", ActivityKind.Consumer);
}
