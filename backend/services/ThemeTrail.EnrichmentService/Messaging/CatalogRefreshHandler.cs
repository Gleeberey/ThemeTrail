using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Messaging;

public enum HandlingOutcome
{
    /// <summary>Done (processed, duplicate, or republished for a retry): acknowledge the delivery.</summary>
    Ack,

    /// <summary>Reject without requeue so the broker dead-letters the message.</summary>
    DeadLetter,

    /// <summary>Put the message back (service is shutting down or the retry could not be published).</summary>
    Requeue,
}

/// <summary>Everything that happens to one delivery except talking to the channel (ack/nack).</summary>
public sealed class CatalogRefreshHandler(
    CatalogRefreshProcessor processor,
    IMessagePublisher publisher,
    IOptions<EnrichmentOptions> options,
    ILogger<CatalogRefreshHandler> logger)
{
    public async Task<HandlingOutcome> HandleAsync(
        ReadOnlyMemory<byte> body, IReadOnlyBasicProperties properties, CancellationToken stopping)
    {
        var headers = properties.Headers;
        var correlationId = MessageHeaders.GetOrCreateCorrelationId(headers, properties.CorrelationId);
        var attempt = MessageHeaders.GetAttempt(headers);

        using var activity = StartActivity(headers, attempt);
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId,
            ["MessageId"] = properties.MessageId,
            ["Attempt"] = attempt,
        });

        CatalogRefreshRequested command;
        try
        {
            command = MessageParser.ParseCommand(body.Span);
        }
        catch (PermanentFailureException ex)
        {
            logger.LogWarning(ex, "Poison message rejected to the dead-letter queue.");
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            return HandlingOutcome.DeadLetter;
        }

        using var messageScope = logger.BeginScope(new Dictionary<string, object?> { ["MessageId"] = command.MessageId });
        activity?.SetTag("themetrail.message_id", command.MessageId.ToString());
        activity?.SetTag("themetrail.city_id", command.CityId);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            timeout.CancelAfter(options.Value.ProcessingTimeout);

            var result = await processor.ProcessAsync(command, timeout.Token);
            var announced = result switch
            {
                ProcessingResult.Updated u => u.Event,
                ProcessingResult.Duplicate d => d.Event,
                _ => throw new InvalidOperationException("Unknown processing result."),
            };
            await PublishUpdatedAsync(announced, correlationId, headers, stopping);
            logger.LogInformation(
                "City {CityId} announced: {Routes} routes and {Places} places changed.",
                announced.CityId, announced.RoutesChanged, announced.PlacesChanged);
            return HandlingOutcome.Ack;
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return HandlingOutcome.Requeue;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            return await HandleFailureAsync(ex, body, properties, command, correlationId, attempt, activity, stopping);
        }
    }

    private async Task<HandlingOutcome> HandleFailureAsync(
        Exception failure, ReadOnlyMemory<byte> body, IReadOnlyBasicProperties properties, CatalogRefreshRequested command,
        string correlationId, int attempt, Activity? activity, CancellationToken stopping)
    {
        var settings = options.Value;
        if (RetryPolicy.Decide(attempt, settings.MaxAttempts, failure) == FailureAction.DeadLetter)
        {
            logger.LogError(failure, "Attempt {Attempt} failed; the message goes to the dead-letter queue.", attempt);
            return HandlingOutcome.DeadLetter;
        }

        logger.LogWarning(failure, "Attempt {Attempt} of {MaxAttempts} failed; retrying.", attempt, settings.MaxAttempts);
        try
        {
            await Task.Delay(RetryPolicy.Backoff(attempt, settings.RetryBackoff), stopping);
            await publisher.PublishAsync(
                MessagingTopology.CommandsExchange,
                MessagingTopology.CatalogRefreshRequestedRoutingKey,
                body.ToArray(),
                command.MessageId,
                MessageHeaders.Build(correlationId, attempt + 1, activity, properties.Headers),
                stopping);
            return HandlingOutcome.Ack;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The retry could not be published; the message is requeued.");
            return HandlingOutcome.Requeue;
        }
    }

    private async Task PublishUpdatedAsync(
        CatalogUpdated message, string correlationId, IDictionary<string, object?>? incoming, CancellationToken ct)
    {
        using var activity = Telemetry.ActivitySource.StartActivity(
            $"{MessagingTopology.CatalogUpdatedRoutingKey} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", MessagingTopology.EventsExchange);

        await publisher.PublishAsync(
            MessagingTopology.EventsExchange,
            MessagingTopology.CatalogUpdatedRoutingKey,
            MessageParser.Serialize(message),
            message.MessageId,
            MessageHeaders.Build(correlationId, attempt: null, activity ?? Activity.Current, incoming),
            ct);
    }

    private static Activity? StartActivity(IDictionary<string, object?>? headers, int attempt)
    {
        var name = $"{MessagingTopology.CatalogRefreshRequestedRoutingKey} process";
        var activity = MessageHeaders.TryExtractTraceContext(headers, out var parent)
            ? Telemetry.ActivitySource.StartActivity(name, ActivityKind.Consumer, parent)
            : Telemetry.ActivitySource.StartActivity(name, ActivityKind.Consumer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", MessagingTopology.CatalogRefreshQueue);
        activity?.SetTag("messaging.operation", "process");
        activity?.SetTag("themetrail.attempt", attempt);
        return activity;
    }
}
