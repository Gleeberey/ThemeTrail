using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.Messaging;

public interface ICatalogRefreshPublisher
{
    /// <summary>False when <c>RabbitMq:Host</c> is not configured.</summary>
    bool IsEnabled { get; }

    /// <summary>Publishes a <see cref="CatalogRefreshRequested"/> command and waits for the broker confirm.</summary>
    /// <exception cref="MessagePublishException">The broker did not confirm the message.</exception>
    Task<CatalogRefreshRequested> PublishRefreshAsync(
        int cityId, string? correlationId, CancellationToken cancellationToken);
}

public sealed class MessagePublishException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class DisabledCatalogRefreshPublisher : ICatalogRefreshPublisher
{
    public bool IsEnabled => false;

    public Task<CatalogRefreshRequested> PublishRefreshAsync(
        int cityId, string? correlationId, CancellationToken cancellationToken)
        => throw new MessagePublishException("Messaging is not configured.");
}
