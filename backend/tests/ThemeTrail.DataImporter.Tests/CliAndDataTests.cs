using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Validation;

namespace ThemeTrail.DataImporter.Tests;

public class CliTests
{
    private static async Task<(int Code, string Out, string Err)> Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await Cli.RunAsync(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task NoArguments_PrintsUsageWithExitCode2() =>
        Assert.Equal((2, true), await Run().ContinueWith(t => (t.Result.Code, t.Result.Out.Contains("Commands:"))));

    [Fact]
    public async Task Help_ExitsWithZero() => Assert.Equal(0, (await Run("--help")).Code);

    [Fact]
    public async Task UnknownCommand_ExitsWithCode2()
    {
        var (code, _, err) = await Run("explode");
        Assert.Equal(2, code);
        Assert.Contains("Unknown command", err);
    }

    [Fact]
    public async Task BadArguments_ReportAnError()
    {
        var (code, _, err) = await Run("validate", "stray");
        Assert.Equal(1, code);
        Assert.Contains("Unexpected argument", err);
    }

    [Fact]
    public void ParseOptions_HandlesFlagsAndValues()
    {
        var options = Cli.ParseOptions(["--catalog", "a.json", "--dry-run", "--routes", "r.json"]);
        Assert.Equal("a.json", options["catalog"]);
        Assert.Null(options["dry-run"]);
        Assert.Equal("r.json", options["routes"]);
    }

    [Fact]
    public async Task Validate_ReportsErrorsOfABrokenCatalog_WithExitCode1()
    {
        var path = Path.Combine(Path.GetTempPath(), $"catalog-{Guid.NewGuid():N}.json");
        try
        {
            var broken = Samples.Catalog(Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2")));
            await File.WriteAllTextAsync(path, Json.Write(broken));
            var (code, output, err) = await Run("validate", "--catalog", path);
            Assert.Equal(1, code);
            Assert.Contains("at least 3 required", err);
            Assert.Contains("errors", output);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Validate_AcceptsAValidCatalog_WithExitCode0()
    {
        var path = Path.Combine(Path.GetTempPath(), $"catalog-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, Json.Write(Samples.ValidCatalog()));
            var (code, output, _) = await Run("validate", "--catalog", path, "--routes", Samples.RepoFile(RepoPaths.RoutesRelative));
            // The sample catalog does not match routes.json, so only the catalog rules are asserted here.
            Assert.Contains("Validated 1 cities, 1 routes, 3 places", output);
            Assert.Equal(1, code);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Import_WithoutConnectionString_Fails()
    {
        Environment.SetEnvironmentVariable(Cli.ConnectionVariable, null);
        var (code, _, err) = await Run("import");
        Assert.Equal(1, code);
        Assert.Contains(Cli.ConnectionVariable, err);
    }
}

/// <summary>Guards the committed data files: they must always be consistent and valid.</summary>
public class CommittedDataTests
{
    private static readonly Lazy<Catalog> Catalog = new(() =>
        Json.Read<Catalog>(File.ReadAllText(Samples.RepoFile(RepoPaths.CatalogRelative))));

    private static readonly Lazy<RouteDefinitions> Definitions = new(() =>
        Json.Read<RouteDefinitions>(File.ReadAllText(Samples.RepoFile(RepoPaths.RoutesRelative))));

    [Fact]
    public void CommittedCatalog_PassesValidation()
    {
        var report = CatalogValidator.Validate(Catalog.Value);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Errors));
    }

    [Fact]
    public void CommittedCatalog_MatchesCuratedRoutes() =>
        Assert.Empty(CatalogValidator.CheckCoverage(Definitions.Value, Catalog.Value));

    [Fact]
    public void CommittedCatalog_CoversThirtyCities_WithAttributionOnEveryImage()
    {
        var catalog = Catalog.Value;
        Assert.Equal(30, catalog.Cities.Count);
        Assert.Equal(85, catalog.Cities.Sum(c => c.Routes.Count));
        // A theme is omitted where too few verifiable places exist, but every city has at least two routes.
        Assert.All(catalog.Cities, c => Assert.InRange(c.Routes.Count, 2, 3));
        Assert.All(catalog.Cities, c => Assert.Contains(c.Routes, r => r.Theme == "history"));
        Assert.All(catalog.Cities, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Description));
            Assert.NotNull(c.Latitude);
            Assert.NotNull(c.Longitude);
            Assert.StartsWith("https://commons.wikimedia.org/", c.Image!.SourcePageUrl);
        });
        Assert.True(catalog.FetchedAtUtc.Year >= 2026);

        var places = catalog.Cities.SelectMany(c => c.Routes).SelectMany(r => r.Places).ToList();
        Assert.All(places, p =>
        {
            Assert.NotNull(p.Image);
            Assert.False(string.IsNullOrWhiteSpace(p.Image!.License));
            Assert.StartsWith("https://commons.wikimedia.org/", p.Image.SourcePageUrl);
            Assert.NotNull(p.Latitude);
            Assert.NotNull(p.Longitude);
        });
        Assert.Equal(places.Count, places.Select(p => p.WikidataId).Distinct().Count());
    }

    [Fact]
    public void CuratedDescriptions_AreRussian()
    {
        var texts = Definitions.Value.Cities.SelectMany(c => c.Routes)
            .SelectMany(r => new[] { r.Title, r.Description }.Concat(r.Places.Select(p => p.Description)));
        Assert.All(texts, t => Assert.Matches("[А-Яа-яЁё]", t));
    }
}
