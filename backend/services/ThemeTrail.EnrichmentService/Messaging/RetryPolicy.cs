using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Messaging;

public enum FailureAction
{
    /// <summary>Republish the message with an incremented attempt counter.</summary>
    Retry,

    /// <summary>Reject without requeue: the broker moves the message to the dead-letter queue.</summary>
    DeadLetter,
}

public static class RetryPolicy
{
    /// <param name="attempt">The attempt that just failed (1-based).</param>
    public static FailureAction Decide(int attempt, int maxAttempts, Exception failure) =>
        failure is PermanentFailureException || attempt >= maxAttempts ? FailureAction.DeadLetter : FailureAction.Retry;

    /// <summary>Linear backoff: the pause grows with every attempt that failed.</summary>
    public static TimeSpan Backoff(int attempt, TimeSpan baseDelay) =>
        baseDelay <= TimeSpan.Zero ? TimeSpan.Zero : baseDelay * Math.Max(1, attempt);
}
