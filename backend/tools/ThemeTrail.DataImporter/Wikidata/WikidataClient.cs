using System.Text.RegularExpressions;

namespace ThemeTrail.DataImporter.Wikidata;

public sealed partial class WikidataClient(HttpClient http, TimeSpan? batchDelay = null)
{
    public const string Endpoint = "https://www.wikidata.org/w/api.php";
    public const int BatchSize = 50;

    private readonly TimeSpan _batchDelay = batchDelay ?? TimeSpan.FromMilliseconds(250);

    [GeneratedRegex("^Q[1-9][0-9]*$")]
    private static partial Regex QidPattern();

    public static bool IsValidQid(string id) => QidPattern().IsMatch(id);

    /// <summary>Fetches items in sequential batches of at most 50 ids (wbgetentities limit).</summary>
    public async Task<IReadOnlyDictionary<string, WikidataEntity>> GetEntitiesAsync(
        IEnumerable<string> ids, bool labelsOnly, CancellationToken cancellationToken, IReadOnlyList<string>? languages = null)
    {
        var distinct = ids.Distinct(StringComparer.Ordinal).ToList();
        foreach (var id in distinct)
        {
            if (!IsValidQid(id)) throw new ArgumentException($"'{id}' is not a valid Wikidata QID.");
        }

        var languageList = string.Join("%7C", (languages is { Count: > 0 } ? languages : ["ru", "en"]).Select(Uri.EscapeDataString));
        var result = new Dictionary<string, WikidataEntity>(StringComparer.Ordinal);
        for (var offset = 0; offset < distinct.Count; offset += BatchSize)
        {
            if (offset > 0) await Task.Delay(_batchDelay, cancellationToken);

            var batch = distinct.Skip(offset).Take(BatchSize);
            var props = labelsOnly ? "labels" : "labels|claims|sitelinks";
            var url = $"{Endpoint}?action=wbgetentities&format=json&ids={string.Join("%7C", batch)}"
                + $"&props={Uri.EscapeDataString(props)}&languages={languageList}&sitefilter=ruwiki%7Cenwiki";

            using var response = await http.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            foreach (var (id, entity) in WikidataParser.ParseEntities(json)) result[id] = entity;
        }
        return result;
    }
}
