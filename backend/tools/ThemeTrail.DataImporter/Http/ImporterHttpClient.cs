namespace ThemeTrail.DataImporter.Http;

public static class ImporterHttpClient
{
    /// <summary>Wikimedia User-Agent policy: a descriptive agent with a project URL and no personal data.</summary>
    public const string UserAgent = "ThemeTrail-DataImporter/1.0 (https://github.com/Gleeberey/ThemeTrail)";

    public static HttpClient Create()
    {
        var client = new HttpClient(new RetryHandler(new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        }))
        {
            Timeout = TimeSpan.FromSeconds(60),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }
}
