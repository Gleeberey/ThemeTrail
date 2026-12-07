using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ThemeTrail.DataImporter.Routing;

/// <summary>Writes a polyline as one compact [lat,lon] pair per line so catalog.json stays diff-friendly.</summary>
public sealed class CoordinateListConverter : JsonConverter<IReadOnlyList<double[]>>
{
    public override IReadOnlyList<double[]> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<double[][]>(ref reader, options) ?? [];

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<double[]> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var pair in value)
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"[{pair[0]:0.######},{pair[1]:0.######}]");
            writer.WriteRawValue(text);
        }
        writer.WriteEndArray();
    }
}
