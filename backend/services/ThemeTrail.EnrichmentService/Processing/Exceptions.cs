namespace ThemeTrail.EnrichmentService.Processing;

/// <summary>A failure that retrying cannot fix (poison message, unknown city, invalid catalog): dead-letter at once.</summary>
public sealed class PermanentFailureException : Exception
{
    public PermanentFailureException(string message) : base(message) { }

    public PermanentFailureException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>The message id is already recorded in processed_message.</summary>
public sealed class DuplicateMessageException(Guid messageId)
    : Exception($"Message {messageId} was already processed.")
{
    public Guid MessageId { get; } = messageId;
}
