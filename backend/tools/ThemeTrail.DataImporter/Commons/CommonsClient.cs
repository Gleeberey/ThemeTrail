namespace ThemeTrail.DataImporter.Commons;

public sealed class CommonsClient(HttpClient http, TimeSpan? batchDelay = null)
{
    public const string Endpoint = "https://commons.wikimedia.org/w/api.php";
    public const int BatchSize = 40;
    public const int ThumbnailWidth = 800;

    private readonly TimeSpan _batchDelay = batchDelay ?? TimeSpan.FromMilliseconds(250);

    public async Task<IReadOnlyDictionary<string, CommonsImageInfo>> GetImageInfoAsync(
        IEnumerable<string> fileNames, CancellationToken cancellationToken)
    {
        var names = fileNames.Select(CommonsParser.NormalizeTitle).Distinct(StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, CommonsImageInfo>(StringComparer.Ordinal);

        for (var offset = 0; offset < names.Count; offset += BatchSize)
        {
            if (offset > 0) await Task.Delay(_batchDelay, cancellationToken);

            var titles = string.Join("|", names.Skip(offset).Take(BatchSize).Select(n => "File:" + n));
            var url = $"{Endpoint}?action=query&format=json&prop=imageinfo&iiprop=url%7Cextmetadata"
                + $"&iiurlwidth={ThumbnailWidth}&iiextmetadatalanguage=en&titles={Uri.EscapeDataString(titles)}";

            using var response = await http.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            foreach (var (name, info) in CommonsParser.ParseImageInfo(json)) result[name] = info;
        }
        return result;
    }
}
