namespace ThemeTrail.DataImporter;

public static class RepoPaths
{
    public const string RoutesRelative = "data/curation/routes.json";
    public const string CatalogRelative = "data/enriched/catalog.json";

    /// <summary>Walks up from the start directory until the repository root (contains routes.json) is found.</summary>
    public static string FindRepoRoot(string? start = null)
    {
        var dir = new DirectoryInfo(start ?? Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, RoutesRelative))) return dir.FullName;
            dir = dir.Parent;
        }
        dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, RoutesRelative))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException($"Could not find {RoutesRelative} above the working directory.");
    }
}
