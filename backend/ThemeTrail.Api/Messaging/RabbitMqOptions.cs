namespace ThemeTrail.Api.Messaging;

/// <summary>
/// RabbitMQ settings (<c>RabbitMq:*</c>). Messaging is enabled only when <c>RabbitMq:Host</c> is set;
/// otherwise the publisher and the consumer are disabled and the admin endpoint answers 503.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";
    public const string HostKey = "RabbitMq:Host";

    public string? Host { get; set; }
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";

    /// <summary>Unacknowledged messages the consumer may hold.</summary>
    public ushort Prefetch { get; set; } = 10;

    /// <summary>Pause before a failed message is re-queued (multiplied by the attempt number).</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Pause between attempts to reach an unavailable broker.</summary>
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(5);
}
