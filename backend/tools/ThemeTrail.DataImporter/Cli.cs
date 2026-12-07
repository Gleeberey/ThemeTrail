using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Http;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Routing;
using ThemeTrail.DataImporter.Validation;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter;

public static class Cli
{
    public const string ConnectionVariable = "THEMETRAIL_IMPORT_CONNECTION";

    public const string Usage = """
        ThemeTrail data importer

        Commands:
          fetch     [--routes <routes.json>] [--output <catalog.json>] [--skip-paths]
                    Reads curated routes, queries Wikidata and Wikimedia Commons, writes the enriched catalog.
                    Then computes the walking paths (see 'paths') unless --skip-paths is given.
          paths     [--catalog <catalog.json>]
                    Computes the real pedestrian path of every route with the FOSSGIS OSRM foot router
                    (one request per route, at least one second apart) and updates the catalog in place.
          validate  [--catalog <catalog.json>] [--routes <routes.json>]
                    Checks coordinates, free licenses, duplicates, route sizes and walking distances.
          import    [--catalog <catalog.json>] [--dry-run] [--allow-any-role]
                    Upserts the catalog into PostgreSQL. The connection string is read from the
                    environment variable (never pass it on the command line):
                    THEMETRAIL_IMPORT_CONNECTION  (use the themetrail_importer role)
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, CancellationToken ct = default)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            await output.WriteLineAsync(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            var options = ParseOptions(args.Skip(1).ToArray());
            return args[0] switch
            {
                "fetch" => await FetchAsync(options, output, ct),
                "paths" => await PathsAsync(options, output, ct),
                "validate" => await ValidateAsync(options, output, error),
                "import" => await ImportAsync(options, output, ct),
                _ => await Unknown(args[0], output, error),
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
            or HttpRequestException or ArgumentException or System.Text.Json.JsonException or Npgsql.NpgsqlException)
        {
            await error.WriteLineAsync($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> Unknown(string command, TextWriter output, TextWriter error)
    {
        await error.WriteLineAsync($"Unknown command '{command}'.");
        await output.WriteLineAsync(Usage);
        return 2;
    }

    public static Dictionary<string, string?> ParseOptions(string[] args)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unexpected argument '{args[i]}'.");
            var key = args[i][2..];
            var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            result[key] = hasValue ? args[++i] : null;
        }
        return result;
    }

    private static string PathOption(Dictionary<string, string?> options, string name, string relativeDefault) =>
        options.TryGetValue(name, out var value) && value is not null
            ? Path.GetFullPath(value)
            : Path.Combine(RepoPaths.FindRepoRoot(), relativeDefault);

    private static async Task<int> FetchAsync(Dictionary<string, string?> options, TextWriter output, CancellationToken ct)
    {
        var routesPath = PathOption(options, "routes", RepoPaths.RoutesRelative);
        var outputPath = PathOption(options, "output", RepoPaths.CatalogRelative);

        var definitions = Json.Read<RouteDefinitions>(await File.ReadAllTextAsync(routesPath, ct));
        using var http = ImporterHttpClient.Create();
        var fetcher = new CatalogFetcher(new WikidataClient(http), new CommonsClient(http));
        var catalog = await fetcher.FetchAsync(definitions, output, ct);
        if (!options.ContainsKey("skip-paths")) catalog = await ComputePathsAsync(http, catalog, output, ct);

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        await File.WriteAllTextAsync(outputPath, Json.Write(catalog) + "\n", ct);
        await output.WriteLineAsync($"Wrote {outputPath}");
        return 0;
    }

    private static async Task<Catalog> ComputePathsAsync(HttpClient http, Catalog catalog, TextWriter output, CancellationToken ct)
    {
        await output.WriteLineAsync("Computing walking paths (OSRM foot, one request per route)...");
        var updated = await new PathBuilder(new OsrmClient(http)).ApplyAsync(catalog, output, ct);
        var paths = updated.Cities.SelectMany(c => c.Routes).Where(r => r.Path is not null).ToList();
        await output.WriteLineAsync(
            string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Paths: {paths.Count} routes, {paths.Sum(r => r.Path!.DistanceMeters) / 1000.0:F1} km in total."));
        return updated;
    }

    private static async Task<int> PathsAsync(Dictionary<string, string?> options, TextWriter output, CancellationToken ct)
    {
        var catalogPath = PathOption(options, "catalog", RepoPaths.CatalogRelative);
        var catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(catalogPath, ct));

        using var http = ImporterHttpClient.Create();
        catalog = await ComputePathsAsync(http, catalog, output, ct);

        await File.WriteAllTextAsync(catalogPath, Json.Write(catalog) + "\n", ct);
        await output.WriteLineAsync($"Wrote {catalogPath}");
        return 0;
    }

    private static async Task<int> ValidateAsync(Dictionary<string, string?> options, TextWriter output, TextWriter error)
    {
        var catalogPath = PathOption(options, "catalog", RepoPaths.CatalogRelative);
        var catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(catalogPath));
        var report = CatalogValidator.Validate(catalog);

        var problems = report.Errors.ToList();
        if (options.ContainsKey("routes") || File.Exists(Path.Combine(RepoPaths.FindRepoRoot(), RepoPaths.RoutesRelative)))
        {
            var routesPath = PathOption(options, "routes", RepoPaths.RoutesRelative);
            problems.AddRange(CatalogValidator.CheckCoverage(Json.Read<RouteDefinitions>(await File.ReadAllTextAsync(routesPath)), catalog));
        }

        foreach (var warning in report.Warnings) await output.WriteLineAsync($"WARNING: {warning}");
        foreach (var problem in problems) await error.WriteLineAsync($"ERROR: {problem}");

        var places = catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).ToList();
        await output.WriteLineAsync(
            $"Validated {catalog.Cities.Count} cities, {catalog.Cities.Sum(c => c.Routes.Count)} routes, {places.Count} places: "
            + $"{problems.Count} errors, {report.Warnings.Count} warnings (fetched {catalog.FetchedAtUtc:u}).");
        return problems.Count == 0 ? 0 : 1;
    }

    private static async Task<int> ImportAsync(Dictionary<string, string?> options, TextWriter output, CancellationToken ct)
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException($"Set the {ConnectionVariable} environment variable (themetrail_importer role).");

        var catalogPath = PathOption(options, "catalog", RepoPaths.CatalogRelative);
        var catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(catalogPath, ct));

        var validation = CatalogValidator.Validate(catalog);
        if (!validation.IsValid)
            throw new InvalidOperationException(
                $"Catalog is invalid ({validation.Errors.Count} errors); run 'validate' first. First error: {validation.Errors[0]}");

        var report = await new CatalogImporter().ImportAsync(
            connection,
            catalog,
            new ImportOptions { DryRun = options.ContainsKey("dry-run"), AllowAnyRole = options.ContainsKey("allow-any-role") },
            output,
            ct);

        await output.WriteLineAsync("Import summary: " + report);
        foreach (var legacy in report.UnmatchedLegacyPlaces)
            await output.WriteLineAsync($"  LEGACY (left untouched): id {legacy.Id} {legacy.CityName} / {legacy.Name} / {legacy.Address}");
        foreach (var orphan in report.OrphanLinks)
            await output.WriteLineAsync($"  NOT IN CATALOG (kept, listed last): {orphan}");
        return 0;
    }
}
