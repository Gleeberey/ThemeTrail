using ThemeTrail.Api.Caching;

namespace ThemeTrail.Api.Messaging;

public static class MessagingExtensions
{
    public static bool IsEnabled(IConfiguration configuration)
        => !string.IsNullOrWhiteSpace(configuration[RabbitMqOptions.HostKey]);

    /// <summary>
    /// Registers the command publisher, the CatalogUpdated consumer and the broker health check, but only
    /// when <c>RabbitMq:Host</c> is configured.
    /// </summary>
    public static IServiceCollection AddCatalogMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.Section));

        if (!IsEnabled(configuration))
        {
            services.AddSingleton<ICatalogRefreshPublisher, DisabledCatalogRefreshPublisher>();
            return services;
        }

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.AddSingleton<ICatalogRefreshPublisher, RabbitMqCatalogRefreshPublisher>();
        services.AddSingleton<CatalogUpdatedHandler>();
        services.AddHostedService<CatalogUpdatedConsumer>();
        services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>(
            "rabbitmq",
            failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded,
            tags: ["ready"],
            timeout: TimeSpan.FromSeconds(2));

        return services;
    }
}
