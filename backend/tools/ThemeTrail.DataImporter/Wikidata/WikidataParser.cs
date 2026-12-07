using System.Text.Json;

namespace ThemeTrail.DataImporter.Wikidata;

/// <summary>Parses a wbgetentities response. Pure function, no I/O.</summary>
public static class WikidataParser
{
    public static IReadOnlyDictionary<string, WikidataEntity> ParseEntities(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, WikidataEntity>(StringComparer.Ordinal);

        if (doc.RootElement.TryGetProperty("error", out var error))
        {
            var info = error.TryGetProperty("info", out var i) ? i.GetString() : "unknown error";
            throw new InvalidDataException($"Wikidata API error: {info}");
        }

        if (!doc.RootElement.TryGetProperty("entities", out var entities)) return result;

        foreach (var property in entities.EnumerateObject())
        {
            var element = property.Value;
            if (element.TryGetProperty("missing", out _)) continue;
            var id = element.TryGetProperty("id", out var idElement) ? idElement.GetString() ?? property.Name : property.Name;
            result[id] = ParseEntity(id, element);
        }
        return result;
    }

    public static WikidataEntity ParseEntity(string id, JsonElement entity)
    {
        var labels = new Dictionary<string, string>();
        if (entity.TryGetProperty("labels", out var labelsElement))
        {
            foreach (var label in labelsElement.EnumerateObject())
            {
                if (label.Value.TryGetProperty("value", out var v) && v.GetString() is { Length: > 0 } text)
                    labels[label.Name] = text;
            }
        }

        var sitelinks = new Dictionary<string, string>();
        if (entity.TryGetProperty("sitelinks", out var sitelinksElement))
        {
            foreach (var link in sitelinksElement.EnumerateObject())
            {
                if (link.Value.TryGetProperty("title", out var t) && t.GetString() is { Length: > 0 } title)
                    sitelinks[link.Name] = title;
            }
        }

        decimal? lat = null, lon = null;
        var images = new List<string>();
        string? address = null, street = null, house = null, district = null;

        if (entity.TryGetProperty("claims", out var claims))
        {
            var coordinate = BestStatement(claims, "P625");
            if (coordinate is { } c && TryValue(c, out var cv)
                && cv.TryGetProperty("latitude", out var la) && cv.TryGetProperty("longitude", out var lo))
            {
                lat = Math.Round(la.GetDecimal(), 6);
                lon = Math.Round(lo.GetDecimal(), 6);
            }

            foreach (var file in AllStatements(claims, "P18"))
            {
                if (TryValue(file, out var iv) && iv.ValueKind == JsonValueKind.String && iv.GetString() is { Length: > 0 } name)
                    images.Add(name);
            }

            if (BestStatement(claims, "P6375") is { } addr && TryValue(addr, out var av)
                && av.TryGetProperty("text", out var text))
                address = text.GetString();

            if (BestStatement(claims, "P669") is { } st && TryValue(st, out var sv)
                && sv.TryGetProperty("id", out var sid))
            {
                street = sid.GetString();
                if (st.TryGetProperty("qualifiers", out var q) && q.TryGetProperty("P670", out var numbers))
                {
                    foreach (var n in numbers.EnumerateArray())
                    {
                        if (n.TryGetProperty("datavalue", out var dv) && dv.TryGetProperty("value", out var nv)
                            && nv.ValueKind == JsonValueKind.String)
                        {
                            house = nv.GetString();
                            break;
                        }
                    }
                }
            }

            if (BestStatement(claims, "P131") is { } dist && TryValue(dist, out var dvv)
                && dvv.TryGetProperty("id", out var did))
                district = did.GetString();
        }

        return new WikidataEntity(id, labels, sitelinks, lat, lon, images, address, street, house, district);
    }

    /// <summary>All non-deprecated statements, preferred rank first.</summary>
    private static IEnumerable<JsonElement> AllStatements(JsonElement claims, string property)
    {
        if (!claims.TryGetProperty(property, out var statements) || statements.ValueKind != JsonValueKind.Array)
            return [];
        var usable = statements.EnumerateArray()
            .Where(s => (s.TryGetProperty("rank", out var r) ? r.GetString() : "normal") != "deprecated")
            .ToList();
        return usable.Where(IsPreferred).Concat(usable.Where(s => !IsPreferred(s)));

        static bool IsPreferred(JsonElement s) => s.TryGetProperty("rank", out var r) && r.GetString() == "preferred";
    }

    /// <summary>Preferred-rank statement if any, otherwise the first normal-rank one. Deprecated statements are ignored.</summary>
    private static JsonElement? BestStatement(JsonElement claims, string property)
    {
        if (!claims.TryGetProperty(property, out var statements) || statements.ValueKind != JsonValueKind.Array)
            return null;

        JsonElement? normal = null;
        foreach (var statement in statements.EnumerateArray())
        {
            var rank = statement.TryGetProperty("rank", out var r) ? r.GetString() : "normal";
            if (rank == "deprecated" || !TryValue(statement, out _)) continue;
            if (rank == "preferred") return statement;
            normal ??= statement;
        }
        return normal;
    }

    private static bool TryValue(JsonElement statement, out JsonElement value)
    {
        value = default;
        return statement.TryGetProperty("mainsnak", out var snak)
            && snak.TryGetProperty("snaktype", out var type) && type.GetString() == "value"
            && snak.TryGetProperty("datavalue", out var dv)
            && dv.TryGetProperty("value", out value);
    }
}
