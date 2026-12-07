using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.EnrichmentService;

/// <summary>RabbitMQ connection settings (section <c>RabbitMq</c>). The password comes from the environment.</summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "themetrail";
    public string Password { get; set; } = "";
    public string VirtualHost { get; set; } = "/";
}

/// <summary>Behaviour of the enrichment worker (section <c>Enrichment</c>).</summary>
public sealed class EnrichmentOptions
{
    public const string SectionName = "Enrichment";
    public const string ImporterConnectionName = "Importer";

    /// <summary>Curated route definitions (the same file the data importer reads).</summary>
    public string RoutesFile { get; set; } = "data/curation/routes.json";

    /// <summary>Processing attempts before a message is dead-lettered.</summary>
    public int MaxAttempts { get; set; } = MessagingTopology.MaxAttempts;

    /// <summary>Pause before a failed message is republished; multiplied by the attempt number.</summary>
    public TimeSpan RetryBackoff { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Upper bound for refreshing one city (network calls to Wikidata, Commons and OSRM included).</summary>
    public TimeSpan ProcessingTimeout { get; set; } = TimeSpan.FromMinutes(15);
}
