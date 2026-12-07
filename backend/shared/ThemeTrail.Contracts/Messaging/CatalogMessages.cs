namespace ThemeTrail.Contracts.Messaging;

/// <summary>
/// Command (API → Enrichment service): re-fetch, validate and import the catalog of one city.
/// Published to <see cref="MessagingTopology.CommandsExchange"/> with
/// <see cref="MessagingTopology.CatalogRefreshRequestedRoutingKey"/>.
/// </summary>
/// <param name="MessageId">Unique id; consumers use it for idempotency (duplicate deliveries are ignored).</param>
/// <param name="CityId">Database id of the city to refresh.</param>
/// <param name="RequestedAtUtc">When the request was made.</param>
public sealed record CatalogRefreshRequested(
    Guid MessageId,
    int CityId,
    DateTimeOffset RequestedAtUtc);

/// <summary>
/// Event (Enrichment service → subscribers): the catalog of a city was refreshed.
/// Published to <see cref="MessagingTopology.EventsExchange"/> with
/// <see cref="MessagingTopology.CatalogUpdatedRoutingKey"/>. The API invalidates its cache on it.
/// </summary>
/// <param name="MessageId">Unique id of this event.</param>
/// <param name="CausationId">MessageId of the command that caused the update.</param>
/// <param name="CityId">Database id of the refreshed city.</param>
/// <param name="RoutesChanged">Routes inserted or updated by the import.</param>
/// <param name="PlacesChanged">Places inserted or updated by the import.</param>
/// <param name="UpdatedAtUtc">When the import was committed.</param>
public sealed record CatalogUpdated(
    Guid MessageId,
    Guid CausationId,
    int CityId,
    int RoutesChanged,
    int PlacesChanged,
    DateTimeOffset UpdatedAtUtc);
