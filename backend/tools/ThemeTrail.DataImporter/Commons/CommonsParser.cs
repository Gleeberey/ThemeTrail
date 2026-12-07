using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ThemeTrail.DataImporter.Commons;

/// <summary>Parses a Commons action=query&amp;prop=imageinfo response. Pure function, no I/O.</summary>
public static partial class CommonsParser
{
    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>Removes markup from Commons metadata values (the Artist field is HTML).</summary>
    public static string? StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var text = WebUtility.HtmlDecode(HtmlTag().Replace(html, " "));
        text = Whitespace().Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>Commons appends utm_* query parameters to thumbnail URLs; the bare URL serves the same file.</summary>
    public static string? StripTracking(string? url)
    {
        if (url is null) return null;
        var index = url.IndexOf("?utm_", StringComparison.Ordinal);
        return index < 0 ? url : url[..index];
    }

    public static string NormalizeTitle(string title)
    {
        var t = title.Trim().Replace('_', ' ');
        if (t.StartsWith("File:", StringComparison.OrdinalIgnoreCase)) t = t[5..];
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }

    /// <returns>Image info keyed by the normalized file name (without the File: prefix) as requested.</returns>
    public static IReadOnlyDictionary<string, CommonsImageInfo> ParseImageInfo(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, CommonsImageInfo>(StringComparer.Ordinal);
        if (!doc.RootElement.TryGetProperty("query", out var query)) return result;

        // Maps a requested title to the final page title through normalization and redirects.
        var alias = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var listName in new[] { "normalized", "redirects" })
        {
            if (!query.TryGetProperty(listName, out var list)) continue;
            foreach (var item in list.EnumerateArray())
            {
                alias[item.GetProperty("from").GetString()!] = item.GetProperty("to").GetString()!;
            }
        }

        var byFinalTitle = new Dictionary<string, CommonsImageInfo>(StringComparer.Ordinal);
        if (query.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateObject())
            {
                var element = page.Value;
                if (element.TryGetProperty("missing", out _)) continue;
                if (!element.TryGetProperty("imageinfo", out var infos) || infos.GetArrayLength() == 0) continue;

                var title = element.GetProperty("title").GetString()!;
                var info = infos[0];
                var meta = info.TryGetProperty("extmetadata", out var m) ? m : default;

                byFinalTitle[title] = new CommonsImageInfo(
                    NormalizeTitle(title),
                    StripTracking(Str(info, "thumburl")),
                    StripTracking(Str(info, "url")),
                    Str(info, "descriptionurl"),
                    StripHtml(Meta(meta, "Artist")),
                    StripHtml(Meta(meta, "LicenseShortName")),
                    StripHtml(Meta(meta, "LicenseUrl")));
            }
        }

        foreach (var (final, info) in byFinalTitle) result[info.FileName] = info;
        foreach (var (from, _) in alias)
        {
            var current = from;
            for (var i = 0; i < 5 && alias.TryGetValue(current, out var next); i++) current = next;
            if (byFinalTitle.TryGetValue(current, out var found)) result[NormalizeTitle(from)] = found;
        }
        return result;
    }

    private static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static string? Meta(JsonElement meta, string name) =>
        meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(name, out var field)
            ? Str(field, "value") : null;
}
