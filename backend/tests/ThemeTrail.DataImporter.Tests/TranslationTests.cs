using System.Net;
using Npgsql;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Http;
using ThemeTrail.DataImporter.Importing;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Validation;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Tests;

internal static class TranslationSamples
{
    public static LoadedTranslation Loaded(string locale, TranslationFile? file = null, string? fileName = null) =>
        new(fileName ?? locale + ".json", file ?? new TranslationFile(locale, "ai-assisted"));

    public static LabelsFile Labels(params (string Qid, string Locale, string Label)[] items) =>
        new(DateTimeOffset.Parse("2026-12-10T00:00:00Z"), "Wikidata (CC0)",
            items.GroupBy(i => i.Qid).ToDictionary(
                g => g.Key, g => (IReadOnlyDictionary<string, string>)g.ToDictionary(i => i.Locale, i => i.Label)));

    public static TranslationFile Full(Catalog catalog, string locale, string source = "ai-assisted", string suffix = "")
    {
        var city = catalog.Cities[0];
        var route = city.Routes[0];
        return new TranslationFile(locale, source,
            new Dictionary<string, ThemeTranslation?> { [route.Theme] = new($"Theme {locale}{suffix}", "Theme text") },
            new Dictionary<string, CityTranslation?> { [city.WikidataId] = new($"City {locale}{suffix}") },
            new Dictionary<string, RouteTranslation?>
            { [$"{city.WikidataId}/{route.Slug}"] = new($"Route {locale}{suffix}", "Sub", $"Route text{suffix}") },
            new Dictionary<string, PlaceTranslation?> { [route.Places[0].WikidataId] = new($"Place {locale}{suffix}") });
    }
}

public class TranslationValidatorTests
{
    private static readonly Catalog Catalog = Samples.ValidCatalog();

    private static IReadOnlyList<string> Errors(TranslationFile file, string? fileName = null, LabelsFile? labels = null) =>
        TranslationValidator.Validate(Catalog, [TranslationSamples.Loaded(file.Locale, file, fileName)], labels).Errors;

    [Fact]
    public void ValidFile_HasNoErrors() =>
        Assert.Empty(Errors(TranslationSamples.Full(Catalog, "en")));

    [Fact]
    public void LocaleMustMatchTheFileNameAndBeSupported()
    {
        Assert.Contains(Errors(new TranslationFile("en", "curated"), "lt.json"), e => e.Contains("does not match the file name"));
        var errors = Errors(new TranslationFile("ru", "curated"));
        Assert.Contains(errors, e => e.Contains("unsupported locale"));
    }

    [Fact]
    public void SourceMustBeKnown() =>
        Assert.Contains(Errors(new TranslationFile("en", "google")), e => e.Contains("invalid source"));

    [Fact]
    public void UnknownKeysAreReported()
    {
        var file = new TranslationFile("en", "curated",
            new Dictionary<string, ThemeTranslation?> { ["nope"] = new("x") },
            new Dictionary<string, CityTranslation?> { ["Q999"] = new("x") },
            new Dictionary<string, RouteTranslation?> { ["Q216/zzz"] = new("t", null, "d") },
            new Dictionary<string, PlaceTranslation?> { ["Q998"] = new("x") });
        var errors = Errors(file);
        Assert.Equal(4, errors.Count);
        Assert.Contains(errors, e => e.Contains("theme 'nope'"));
        Assert.Contains(errors, e => e.Contains("city 'Q999'"));
        Assert.Contains(errors, e => e.Contains("route 'Q216/zzz'"));
        Assert.Contains(errors, e => e.Contains("place 'Q998'"));
    }

    [Fact]
    public void BlankMissingAndTooLongTextsAreReported()
    {
        var file = new TranslationFile("en", "curated",
            new Dictionary<string, ThemeTranslation?>
            { ["history"] = new(new string('a', 151), " ") },
            new Dictionary<string, CityTranslation?> { ["Q216"] = new(null) },
            new Dictionary<string, RouteTranslation?>
            { ["Q216/history"] = new(new string('t', 201), new string('s', 251), "") },
            new Dictionary<string, PlaceTranslation?> { ["Q1"] = null });
        var errors = Errors(file);
        Assert.Contains(errors, e => e.Contains("name is longer than 150"));
        Assert.Contains(errors, e => e.Contains("theme 'history': description is blank"));
        Assert.Contains(errors, e => e.Contains("city 'Q216': description is missing"));
        Assert.Contains(errors, e => e.Contains("title is longer than 200"));
        Assert.Contains(errors, e => e.Contains("subtitle is longer than 250"));
        Assert.Contains(errors, e => e.Contains("route 'Q216/history': description is blank"));
        Assert.Contains(errors, e => e.Contains("place 'Q1': empty entry"));
    }

    [Fact]
    public void ThemeNameAndRouteTitleAreRequired()
    {
        var file = new TranslationFile("en", "curated",
            new Dictionary<string, ThemeTranslation?> { ["history"] = new(null) },
            Routes: new Dictionary<string, RouteTranslation?> { ["Q216/history"] = new(null, null, "d") });
        var errors = Errors(file);
        Assert.Contains(errors, e => e.Contains("name is missing"));
        Assert.Contains(errors, e => e.Contains("title is missing"));
    }

    [Fact]
    public void NullEntriesOfEverySectionAreReported()
    {
        var file = new TranslationFile("en", "curated",
            new Dictionary<string, ThemeTranslation?> { ["history"] = null },
            new Dictionary<string, CityTranslation?> { ["Q216"] = null },
            new Dictionary<string, RouteTranslation?> { ["Q216/history"] = null });
        Assert.Equal(3, Errors(file).Count(e => e.Contains("empty entry")));
    }

    [Fact]
    public void Labels_AreCheckedForLocaleBlankValuesAndKeys()
    {
        var labels = TranslationSamples.Labels(("Q1", "en", "Cathedral"), ("Q1", "ru", "Собор"), ("Q2", "de", " "), ("Q404", "en", "x"));
        var errors = Errors(new TranslationFile("en", "curated"), labels: labels);
        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, e => e.Contains("unsupported locale 'ru'"));
        Assert.Contains(errors, e => e.Contains("blank de label"));
        Assert.Contains(errors, e => e.Contains("'Q404' is not a city or place"));
    }

    [Fact]
    public void Completeness_CountsTranslatedOverTotalPerLocale()
    {
        var file = new TranslationFile("lt", "curated",
            new Dictionary<string, ThemeTranslation?> { ["history"] = new("Istorija"), ["nope"] = new("x") },
            new Dictionary<string, CityTranslation?> { ["Q216"] = new("Miestas") },
            new Dictionary<string, RouteTranslation?> { ["Q216/history"] = new("T", null, "D") },
            new Dictionary<string, PlaceTranslation?> { ["Q1"] = new("P1"), ["Q2"] = new(" ") });
        var labels = TranslationSamples.Labels(("Q216", "lt", "Vilnius"), ("Q1", "lt", "A"), ("Q2", "lt", "B"), ("Q1", "en", "C"));

        var report = TranslationValidator.Validate(Catalog, [TranslationSamples.Loaded("lt", file)], labels);

        Assert.Equal(7, report.Completeness.Count);
        var lt = report.Completeness.Single(c => c.Locale == "lt");
        Assert.Equal(new LocaleCompleteness("lt", new(1, 1), new(1, 1), new(1, 1), new(1, 1), new(1, 3), new(2, 3)), lt);
        Assert.Equal("lt: themes 1/1, city descriptions 1/1, city names 1/1, routes 1/1, place descriptions 1/3, place names 2/3", lt.ToString());
        var en = report.Completeness.Single(c => c.Locale == "en");
        Assert.Equal(new Coverage(0, 1), en.Themes);
        Assert.Equal(new Coverage(1, 3), en.PlaceNames);
    }
}

public class LabelsFetcherTests
{
    [Fact]
    public async Task Fetch_RequestsTheSevenLanguagesAndSortsTheOutput()
    {
        var handler = new FakeHandler(FakeHandler.Json("""
            { "entities": {
              "Q3": { "id": "Q3", "labels": { "lt": { "value": "Trys" }, "en": { "value": "Three" }, "ru": { "value": "Три" } } },
              "Q1": { "id": "Q1", "labels": { "pl": { "value": "Jeden" } } },
              "Q216": { "id": "Q216", "labels": {} } } }
            """));
        var fetcher = new LabelsFetcher(new WikidataClient(new HttpClient(handler), TimeSpan.Zero));

        var labels = await fetcher.FetchAsync(Samples.ValidCatalog(), TextWriter.Null, CancellationToken.None);

        Assert.Contains("languages=en%7Clt%7Cpl%7Cde%7Cit%7Cfr%7Ces", handler.Requests[0].Query);
        Assert.Equal(["Q1", "Q3"], labels.Labels.Keys);
        Assert.Equal(["en", "lt"], labels.Labels["Q3"].Keys);
        Assert.Equal("Wikidata (CC0)", labels.Source);
    }

    [Fact]
    public async Task LabelsCommand_WritesTheFileNextToTheCatalog()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"labels-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var original = Cli.HttpFactory;
        try
        {
            var catalog = Path.Combine(dir, "catalog.json");
            await File.WriteAllTextAsync(catalog, Json.Write(Samples.ValidCatalog()));
            var handler = new FakeHandler(FakeHandler.Json("""{ "entities": { "Q1": { "id": "Q1", "labels": { "en": { "value": "One" } } } } }"""));
            Cli.HttpFactory = () => new HttpClient(handler);

            var output = new StringWriter();
            var code = await Cli.RunAsync(["labels", "--catalog", catalog], output, new StringWriter());

            Assert.Equal(0, code);
            var written = Json.Read<LabelsFile>(await File.ReadAllTextAsync(Path.Combine(dir, "labels.json")));
            Assert.Equal("One", written.Labels["Q1"]["en"]);
            Assert.Contains("Wrote", output.ToString());

            var custom = Path.Combine(dir, "sub", "custom.json");
            Assert.Equal(0, await Cli.RunAsync(["labels", "--catalog", catalog, "--output", custom], TextWriter.Null, new StringWriter()));
            Assert.True(File.Exists(custom));
        }
        finally
        {
            Cli.HttpFactory = original;
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task ValidateCommand_ChecksAndReportsTranslations()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tr-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(dir, "enriched"));
        Directory.CreateDirectory(Path.Combine(dir, "translations"));
        try
        {
            var catalog = Samples.ValidCatalog();
            var catalogPath = Path.Combine(dir, "enriched", "catalog.json");
            await File.WriteAllTextAsync(catalogPath, Json.Write(catalog));
            await File.WriteAllTextAsync(Path.Combine(dir, "translations", "en.json"), Json.Write(TranslationSamples.Full(catalog, "en")));
            await File.WriteAllTextAsync(Path.Combine(dir, "translations", "lt.json"), Json.Write(new TranslationFile("de", "curated")));

            var output = new StringWriter();
            var error = new StringWriter();
            var code = await Cli.RunAsync(["validate", "--catalog", catalogPath], output, error);

            Assert.Equal(1, code);
            Assert.Contains("lt.json: locale 'de' does not match", error.ToString());
            Assert.Contains("en: themes 1/1", output.ToString());
        }
        finally { Directory.Delete(dir, true); }
    }
}

[Collection(ImporterDatabaseCollection.Name)]
public class TranslationImporterTests(ImporterDatabase db)
{
    private async Task<TranslationImportReport> Import(
        IReadOnlyList<TranslationFile> files, LabelsFile? labels = null, bool dryRun = false, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? db.ImporterConnectionString);
        await connection.OpenAsync();
        return await TranslationImporter.ImportAsync(connection, db.Catalog, files, labels, dryRun, TextWriter.Null, CancellationToken.None);
    }

    private Task Clean() => Import([]);

    private async Task<long> Total() => await db.Count(
        "SELECT (SELECT COUNT(*) FROM city_translations) + (SELECT COUNT(*) FROM theme_translations) "
        + "+ (SELECT COUNT(*) FROM route_translations) + (SELECT COUNT(*) FROM place_translations)");

    [Fact]
    public async Task Import_InsertsEverythingAndIsIdempotent()
    {
        await Clean();
        var city = db.Catalog.Cities[0];
        var place = city.Routes[0].Places[0];
        var files = new[] { TranslationSamples.Full(db.Catalog, "en"), TranslationSamples.Full(db.Catalog, "de", "curated") };
        var labels = TranslationSamples.Labels((city.WikidataId, "en", "Vilnius EN"), (place.WikidataId, "fr", "Lieu FR"), (place.WikidataId, "en", "Place EN"));

        var first = await Import(files, labels);

        // en: theme, city and place rows with their names; de: the same without names; fr: place name.
        Assert.Equal(9, first.Inserted);
        Assert.Equal(0, first.Updated + first.Deleted + first.Unchanged);
        Assert.Equal(9, await Total());
        Assert.Equal("wikidata", await db.Text($"SELECT ct.name_source FROM city_translations ct JOIN cities c ON c.id = ct.city_id WHERE c.wikidata_id = '{city.WikidataId}' AND ct.locale = 'en'"));
        Assert.Equal("City en", await db.Text($"SELECT ct.description FROM city_translations ct JOIN cities c ON c.id = ct.city_id WHERE c.wikidata_id = '{city.WikidataId}' AND ct.locale = 'en'"));
        Assert.Equal("curated", await db.Text("SELECT source FROM route_translations WHERE locale = 'de'"));
        Assert.Equal("Lieu FR", await db.Text("SELECT name FROM place_translations WHERE locale = 'fr'"));

        var second = await Import(files, labels);
        Assert.Equal(0, second.TotalChanges);
        Assert.Equal(9, second.Unchanged);
        Assert.Contains("+0 ~0 -0 =9", second.ToString());
        await Clean();
    }

    [Fact]
    public async Task Import_UpdatesChangedTextsAndDeletesDisappearedTranslations()
    {
        await Clean();
        var city = db.Catalog.Cities[0];
        await Import([TranslationSamples.Full(db.Catalog, "en"), TranslationSamples.Full(db.Catalog, "de")]);

        var report = await Import([TranslationSamples.Full(db.Catalog, "en", suffix: " v2")]);

        Assert.Equal(4, report.Updated);
        Assert.Equal(4, report.Deleted);
        Assert.Equal(0, report.Inserted);
        Assert.Equal("Route text v2", await db.Text("SELECT description FROM route_translations WHERE locale = 'en'"));
        Assert.Equal(0, await db.Count("SELECT COUNT(*) FROM route_translations WHERE locale = 'de'"));
        Assert.Equal(4, await Total());

        var removed = await Import([new TranslationFile("en", "ai-assisted")]);
        Assert.Equal(4, removed.Deleted);
        Assert.Equal(0, await Total());
        Assert.NotNull(city);
    }

    [Fact]
    public async Task Import_DropsANameWhenTheLabelDisappearsButKeepsTheDescription()
    {
        await Clean();
        var city = db.Catalog.Cities[0];
        var files = new[] { TranslationSamples.Full(db.Catalog, "en") };
        await Import(files, TranslationSamples.Labels((city.WikidataId, "en", "Vilnius")));

        var report = await Import(files);

        Assert.Equal(1, report.Updated);
        Assert.Equal(0, await db.Count("SELECT COUNT(*) FROM city_translations WHERE name IS NOT NULL"));
        await Clean();
    }

    [Fact]
    public async Task Import_SkipsEntitiesThatAreNotInTheDatabaseAndBlankEntries()
    {
        await Clean();
        var file = new TranslationFile("en", "curated",
            new Dictionary<string, ThemeTranslation?> { ["no-such-theme"] = new("x"), ["history"] = new(" ") },
            new Dictionary<string, CityTranslation?> { ["Q216"] = null },
            new Dictionary<string, RouteTranslation?> { ["Q216/none"] = new("t", null, "d") },
            new Dictionary<string, PlaceTranslation?> { ["Q1"] = new("d") });

        var report = await Import([file]);

        Assert.Equal(0, report.TotalChanges);
        Assert.Equal(3, report.Skipped);
    }

    [Fact]
    public async Task Import_DryRunRollsBack()
    {
        await Clean();
        var report = await Import([TranslationSamples.Full(db.Catalog, "en")], dryRun: true);
        Assert.Equal(4, report.Inserted);
        Assert.Equal(0, await Total());
    }

    [Fact]
    public async Task Import_ImporterRoleIsAllowedAndTheCheckConstraintsHold()
    {
        await Clean();
        var report = await Import([TranslationSamples.Full(db.Catalog, "en", "curated")], connectionString: db.ImporterConnectionString);
        Assert.Equal(4, report.Inserted);
        await Assert.ThrowsAsync<PostgresException>(() =>
            Import([TranslationSamples.Full(db.Catalog, "xx")], connectionString: db.ImporterConnectionString));
        await Clean();
    }

    [Fact]
    public async Task ImportCommand_FindsTranslationsAndLabelsRelativeToTheCatalog_AndCanSkipThem()
    {
        await Clean();
        var dir = Path.Combine(Path.GetTempPath(), $"imp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(dir, "enriched"));
        Directory.CreateDirectory(Path.Combine(dir, "translations"));
        var previous = Environment.GetEnvironmentVariable(Cli.ConnectionVariable);
        try
        {
            var catalogPath = Path.Combine(dir, "enriched", "catalog.json");
            await File.WriteAllTextAsync(catalogPath, Json.Write(db.Catalog));
            await File.WriteAllTextAsync(Path.Combine(dir, "translations", "en.json"), Json.Write(TranslationSamples.Full(db.Catalog, "en")));
            var qid = db.Catalog.Cities[0].WikidataId;
            await File.WriteAllTextAsync(Path.Combine(dir, "enriched", "labels.json"),
                Json.Write(TranslationSamples.Labels((qid, "lt", "Vilniaus"))));
            Environment.SetEnvironmentVariable(Cli.ConnectionVariable, db.ImporterConnectionString);

            var skipped = new StringWriter();
            Assert.Equal(0, await Cli.RunAsync(["import", "--catalog", catalogPath, "--skip-translations"], skipped, new StringWriter()));
            Assert.DoesNotContain("Translation summary", skipped.ToString());
            Assert.Equal(0, await Total());

            var output = new StringWriter();
            Assert.Equal(0, await Cli.RunAsync(["import", "--catalog", catalogPath], output, new StringWriter()));
            Assert.Contains("Translation summary: translations +5", output.ToString());
            Assert.Equal(5, await Total());

            var bad = Path.Combine(dir, "translations", "en.json");
            await File.WriteAllTextAsync(bad, Json.Write(new TranslationFile("en", "bogus")));
            var error = new StringWriter();
            Assert.Equal(1, await Cli.RunAsync(["import", "--catalog", catalogPath], TextWriter.Null, error));
            Assert.Contains("Translations are invalid", error.ToString());

            Directory.Delete(Path.Combine(dir, "translations"), true);
            var none = new StringWriter();
            Assert.Equal(0, await Cli.RunAsync(["import", "--catalog", catalogPath], none, new StringWriter()));
            Assert.Contains("No translations directory found", none.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(Cli.ConnectionVariable, previous);
            Directory.Delete(dir, true);
            await Clean();
        }
    }
}
