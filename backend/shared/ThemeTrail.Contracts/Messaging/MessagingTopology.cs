namespace ThemeTrail.Contracts.Messaging;

/// <summary>
/// RabbitMQ names shared by all services. Every service declares (idempotently) the parts of the
/// topology it uses, so start-up order does not matter.
/// </summary>
/// <remarks>
/// commands (direct) --catalog.refresh.requested--> enrichment.catalog-refresh --(rejected)--> dlx --> enrichment.catalog-refresh.dlq
/// events   (topic)  --catalog.updated-->           api.catalog-updated       --(rejected)--> dlx --> api.catalog-updated.dlq
/// </remarks>
public static class MessagingTopology
{
    public const string CommandsExchange = "themetrail.commands";
    public const string EventsExchange = "themetrail.events";
    public const string DeadLetterExchange = "themetrail.dlx";

    public const string CatalogRefreshRequestedRoutingKey = "catalog.refresh.requested";
    public const string CatalogUpdatedRoutingKey = "catalog.updated";

    public const string CatalogRefreshQueue = "enrichment.catalog-refresh";
    public const string CatalogRefreshDeadLetterQueue = "enrichment.catalog-refresh.dlq";

    public const string CatalogUpdatedApiQueue = "api.catalog-updated";
    public const string CatalogUpdatedApiDeadLetterQueue = "api.catalog-updated.dlq";

    /// <summary>Content type of every message body (System.Text.Json, camelCase).</summary>
    public const string JsonContentType = "application/json";

    /// <summary>Header carrying the ThemeTrail correlation id across services.</summary>
    public const string CorrelationIdHeader = "x-correlation-id";

    /// <summary>W3C trace context headers (OpenTelemetry propagation through messages).</summary>
    public const string TraceParentHeader = "traceparent";
    public const string TraceStateHeader = "tracestate";

    /// <summary>Header counting processing attempts before a message is dead-lettered.</summary>
    public const string AttemptHeader = "x-attempt";

    /// <summary>Maximum processing attempts before the message goes to the dead-letter queue.</summary>
    public const int MaxAttempts = 3;
}
