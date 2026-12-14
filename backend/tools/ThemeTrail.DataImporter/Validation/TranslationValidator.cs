using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Validation;

public readonly record struct Coverage(int Done, int Total)
{
    public override string ToString() => $"{Done}/{Total}";
}

public sealed record LocaleCompleteness(
    string Locale, Coverage Themes, Coverage Cities, Coverage CityNames, Coverage Routes, Coverage Places, Coverage PlaceNames)
{
    public override string ToString() =>
        $"{Locale}: themes {Themes}, city descriptions {Cities}, city names {CityNames}, routes {Routes}, "
        + $"place descriptions {Places}, place names {PlaceNames}";
}

public sealed record TranslationReport(IReadOnlyList<string> Errors, IReadOnlyList<LocaleCompleteness> Completeness)
{
    public bool IsValid => Errors.Count == 0;
}

public static class TranslationValidator
{
    public const int MaxThemeName = 150;
    public const int MaxRouteTitle = 200;
    public const int MaxRouteSubtitle = 250;

    public static TranslationReport Validate(Catalog catalog, IReadOnlyList<LoadedTranslation> files, LabelsFile? labels)
    {
        var errors = new List<string>();
        var (themes, routes, cities, places) = TranslationRules.Keys(catalog);

        foreach (var (fileName, file) in files)
        {
            var prefix = fileName + ":";
            var expected = Path.GetFileNameWithoutExtension(fileName);
            if (file.Locale != expected) errors.Add($"{prefix} locale '{file.Locale}' does not match the file name.");
            if (!TranslationRules.Locales.Contains(file.Locale)) errors.Add($"{prefix} unsupported locale '{file.Locale}'.");
            if (!TranslationRules.Sources.Contains(file.Source ?? "")) errors.Add($"{prefix} invalid source '{file.Source}'.");

            foreach (var (slug, t) in file.Themes ?? Empty<ThemeTranslation>())
            {
                var p = $"{prefix} theme '{slug}':";
                if (!themes.Contains(slug)) errors.Add($"{p} not used by the catalog.");
                if (t is null) { errors.Add($"{p} empty entry."); continue; }
                CheckText(errors, p, "name", t.Name, MaxThemeName, required: true);
                CheckText(errors, p, "description", t.Description, null, required: false);
            }

            foreach (var (qid, t) in file.Cities ?? Empty<CityTranslation>())
            {
                var p = $"{prefix} city '{qid}':";
                if (!cities.Contains(qid)) errors.Add($"{p} not in the catalog.");
                if (t is null) { errors.Add($"{p} empty entry."); continue; }
                CheckText(errors, p, "description", t.Description, null, required: true);
            }

            foreach (var (key, t) in file.Routes ?? Empty<RouteTranslation>())
            {
                var p = $"{prefix} route '{key}':";
                if (!routes.Contains(key)) errors.Add($"{p} not in the catalog.");
                if (t is null) { errors.Add($"{p} empty entry."); continue; }
                CheckText(errors, p, "title", t.Title, MaxRouteTitle, required: true);
                CheckText(errors, p, "subtitle", t.Subtitle, MaxRouteSubtitle, required: false);
                CheckText(errors, p, "description", t.Description, null, required: true);
            }

            foreach (var (qid, t) in file.Places ?? Empty<PlaceTranslation>())
            {
                var p = $"{prefix} place '{qid}':";
                if (!places.Contains(qid)) errors.Add($"{p} not in the catalog.");
                if (t is null) { errors.Add($"{p} empty entry."); continue; }
                CheckText(errors, p, "description", t.Description, null, required: true);
            }
        }

        foreach (var (qid, byLocale) in labels?.Labels ?? new Dictionary<string, IReadOnlyDictionary<string, string>>())
        {
            if (!cities.Contains(qid) && !places.Contains(qid)) errors.Add($"labels: '{qid}' is not a city or place of the catalog.");
            foreach (var (locale, label) in byLocale)
            {
                if (!TranslationRules.Locales.Contains(locale)) errors.Add($"labels: '{qid}' has unsupported locale '{locale}'.");
                if (TranslationRules.IsBlank(label)) errors.Add($"labels: '{qid}' has a blank {locale} label.");
            }
        }

        return new TranslationReport(errors, Completeness(catalog, files, labels));
    }

    public static IReadOnlyList<LocaleCompleteness> Completeness(
        Catalog catalog, IReadOnlyList<LoadedTranslation> files, LabelsFile? labels)
    {
        var (themes, routes, cities, places) = TranslationRules.Keys(catalog);
        var result = new List<LocaleCompleteness>();
        foreach (var locale in TranslationRules.Locales)
        {
            var file = files.Select(f => f.File).FirstOrDefault(f => f.Locale == locale);
            int Count<T>(IReadOnlyDictionary<string, T?>? section, IReadOnlySet<string> keys, Func<T, bool> done)
                where T : class =>
                section?.Count(kv => keys.Contains(kv.Key) && kv.Value is { } v && done(v)) ?? 0;
            int Labelled(IReadOnlySet<string> keys) =>
                keys.Count(k => labels is not null && labels.Labels.TryGetValue(k, out var l)
                    && l.TryGetValue(locale, out var value) && !TranslationRules.IsBlank(value));

            result.Add(new LocaleCompleteness(
                locale,
                new Coverage(Count(file?.Themes, themes, t => !TranslationRules.IsBlank(t.Name)), themes.Count),
                new Coverage(Count(file?.Cities, cities, t => !TranslationRules.IsBlank(t.Description)), cities.Count),
                new Coverage(Labelled(cities), cities.Count),
                new Coverage(Count(file?.Routes, routes,
                    t => !TranslationRules.IsBlank(t.Title) && !TranslationRules.IsBlank(t.Description)), routes.Count),
                new Coverage(Count(file?.Places, places, t => !TranslationRules.IsBlank(t.Description)), places.Count),
                new Coverage(Labelled(places), places.Count)));
        }
        return result;
    }

    private static IReadOnlyDictionary<string, T?> Empty<T>() where T : class => new Dictionary<string, T?>();

    private static void CheckText(List<string> errors, string prefix, string field, string? value, int? max, bool required)
    {
        if (value is null)
        {
            if (required) errors.Add($"{prefix} {field} is missing.");
        }
        else if (TranslationRules.IsBlank(value)) errors.Add($"{prefix} {field} is blank.");
        else if (max is { } m && value.Length > m) errors.Add($"{prefix} {field} is longer than {m} characters.");
    }
}
