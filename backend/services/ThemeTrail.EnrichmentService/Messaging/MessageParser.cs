using System.Text.Json;
using ThemeTrail.Contracts.Messaging;
using ThemeTrail.EnrichmentService.Processing;

namespace ThemeTrail.EnrichmentService.Messaging;

/// <summary>Serialises messages (System.Text.Json, camelCase) and validates incoming commands.</summary>
public static class MessageParser
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Throws <see cref="PermanentFailureException"/> for a body that can never be processed.</summary>
    public static CatalogRefreshRequested ParseCommand(ReadOnlySpan<byte> body)
    {
        CatalogRefreshRequested? command;
        try
        {
            command = JsonSerializer.Deserialize<CatalogRefreshRequested>(body, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new PermanentFailureException("The message body is not valid JSON for CatalogRefreshRequested.", ex);
        }

        if (command is null) throw new PermanentFailureException("The message body is empty.");
        if (command.MessageId == Guid.Empty) throw new PermanentFailureException("MessageId is missing.");
        if (command.CityId <= 0) throw new PermanentFailureException($"CityId {command.CityId} is not valid.");
        return command;
    }

    public static byte[] Serialize<T>(T message) => JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
}
