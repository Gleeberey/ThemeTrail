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
    /// <summary>Creates the HTTP client of the network commands (replaced by tests).</summary>
    public static Func<HttpClient> HttpFactory { get; set; } = ImporterHttpClient.Create;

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
          labels    [--catalog <catalog.json>] [--output <labels.json>]
                    Fetches the Wikidata labels (CC0) of all city and place items in en, lt, pl, de, it, fr, es
                    (default output: labels.json next to the catalog).
          validate  [--catalog <catalog.json>] [--routes <routes.json>] [--translations <dir>] [--labels <labels.json>]
                    Checks coordinates, free licenses, duplicates, route sizes and walking distances.
                    Also checks the translations (default data/translations, when it exists) and prints
                    their completeness per language.
          import    [--catalog <catalog.json>] [--dry-run] [--allow-any-role]
                    [--translations <dir>] [--labels <labels.json>] [--skip-translations]
                    Upserts the catalog into PostgreSQL. The connection string is read from the
                    environment variable (never pass it on the command line):
                    THEMETRAIL_IMPORT_CONNECTION  (use the themetrail_importer role)
                    After the catalog, the translations are imported too: the directory <catalog dir>/../translations
                    (when it exists) and the labels <catalog dir>/labels.json; --skip-translations leaves them out.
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
                "labels" => await LabelsAsync(options, output, ct),
                "validate" => await ValidateAsync(options, output, error, ct),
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

    private static async Task<int> ValidateAsync(Dictionary<string, string?> options, TextWriter output, TextWriter error, CancellationToken ct)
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

        var translationsDir = TranslationsDirectory(options, catalogPath);
        TranslationReport? translations = null;
        if (translationsDir is not null)
        {
            var files = await TranslationRules.LoadFilesAsync(translationsDir, ct);
            var labels = await TranslationRules.LoadLabelsAsync(LabelsPath(options, catalogPath), ct);
            translations = TranslationValidator.Validate(catalog, files, labels);
            problems.AddRange(translations.Errors);
        }

        foreach (var warning in report.Warnings) await output.WriteLineAsync($"WARNING: {warning}");
        foreach (var problem in problems) await error.WriteLineAsync($"ERROR: {problem}");

        var places = catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).ToList();
        await output.WriteLineAsync(
            $"Validated {catalog.Cities.Count} cities, {catalog.Cities.Sum(c => c.Routes.Count)} routes, {places.Count} places: "
            + $"{problems.Count} errors, {report.Warnings.Count} warnings (fetched {catalog.FetchedAtUtc:u}).");
        if (translations is not null)
        {
            await output.WriteLineAsync($"Translations ({translationsDir}): {translations.Errors.Count} errors. Completeness (translated/total):");
            foreach (var locale in translations.Completeness) await output.WriteLineAsync("  " + locale);
        }
        return problems.Count == 0 ? 0 : 1;
    }

    private static string? TranslationsDirectory(Dictionary<string, string?> options, string catalogPath)
    {
        if (options.TryGetValue("translations", out var value) && value is not null) return Path.GetFullPath(value);
        var fallback = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(catalogPath)!, "..", "translations"));
        return Directory.Exists(fallback) ? fallback : null;
    }

    private static string LabelsPath(Dictionary<string, string?> options, string catalogPath) =>
        options.TryGetValue("labels", out var value) && value is not null
            ? Path.GetFullPath(value)
            : Path.Combine(Path.GetDirectoryName(catalogPath)!, TranslationRules.LabelsRelative);

    private static async Task<int> LabelsAsync(Dictionary<string, string?> options, TextWriter output, CancellationToken ct)
    {
        var catalogPath = PathOption(options, "catalog", RepoPaths.CatalogRelative);
        var outputPath = options.TryGetValue("output", out var value) && value is not null
            ? Path.GetFullPath(value)
            : Path.Combine(Path.GetDirectoryName(catalogPath)!, TranslationRules.LabelsRelative);
        var catalog = Json.Read<Catalog>(await File.ReadAllTextAsync(catalogPath, ct));

        using var http = HttpFactory();
        var labels = await new LabelsFetcher(new WikidataClient(http)).FetchAsync(catalog, output, ct);

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        await File.WriteAllTextAsync(outputPath, Json.Write(labels) + "\n", ct);
        await output.WriteLineAsync($"Wrote {outputPath} ({labels.Labels.Count} items)");
        return 0;
    }

    private static async Task ImportTranslationsAsync(
        Dictionary<string, string?> options, string catalogPath, Catalog catalog, string connectionString,
        TextWriter output, CancellationToken ct)
    {
        var directory = TranslationsDirectory(options, catalogPath);
        if (directory is null)
        {
            await output.WriteLineAsync("No translations directory found; translations skipped.");
            return;
        }

        var files = await TranslationRules.LoadFilesAsync(directory, ct);
        var labels = await TranslationRules.LoadLabelsAsync(LabelsPath(options, catalogPath), ct);
        var validation = TranslationValidator.Validate(catalog, files, labels);
        if (!validation.IsValid)
            throw new InvalidOperationException(
                $"Translations are invalid ({validation.Errors.Count} errors); run validate first. First error: {validation.Errors[0]}");

        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var report = await TranslationImporter.ImportAsync(
            connection, catalog, files.Select(f => f.File).ToList(), labels, options.ContainsKey("dry-run"), output, ct);
        await output.WriteLineAsync("Translation summary: " + report);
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
        if (!options.ContainsKey("skip-translations"))
            await ImportTranslationsAsync(options, catalogPath, catalog, connection, output, ct);
        foreach (var legacy in report.UnmatchedLegacyPlaces)
            await output.WriteLineAsync($"  LEGACY (left untouched): id {legacy.Id} {legacy.CityName} / {legacy.Name} / {legacy.Address}");
        foreach (var orphan in report.OrphanLinks)
            await output.WriteLineAsync($"  NOT IN CATALOG (kept, listed last): {orphan}");
        return 0;
    }
}
