using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Routing;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Validation;

public sealed record ValidationReport(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    public bool IsValid => Errors.Count == 0;
}

public sealed class ValidationOptions
{
    public int MinPlacesPerRoute { get; init; } = 3;

    /// <summary>A leg longer than this (straight line) is an error: it is no longer a casual walk between stops.</summary>
    public double MaxLegMeters { get; init; } = 3000;

    public double WarnLegMeters { get; init; } = 2000;

    /// <summary>A place farther than this from the city centre is almost certainly a wrong Wikidata item.</summary>
    public double MaxDistanceFromCityMeters { get; init; } = 20_000;

    /// <summary>Upper bound for the curated city description (a short introduction, not an article).</summary>
    public int MaxCityDescriptionLength { get; init; } = 1200;

    /// <summary>The path must start and end this close to the first and last located stop (stops are snapped to streets).</summary>
    public double MaxPathEndpointOffsetMeters { get; init; } = 150;

    /// <summary>A walking path cannot be much shorter than the straight line through the stops.</summary>
    public double MinPathToStraightRatio { get; init; } = 0.9;

    public double MinWalkingKmPerHour { get; init; } = 3;
    public double MaxWalkingKmPerHour { get; init; } = 6;
}

public static class CatalogValidator
{
    private static readonly HashSet<string> ThemeSlugs = ["history", "architecture", "heritage"];

    public static ValidationReport Validate(Catalog catalog, ValidationOptions? options = null)
    {
        options ??= new ValidationOptions();
        var errors = new List<string>();
        var warnings = new List<string>();
        var seenQids = new Dictionary<string, string>(StringComparer.Ordinal);
        var seenNames = new HashSet<(string City, string Name, string Address)>();

        if (catalog.Cities.Count == 0) errors.Add("Catalog contains no cities.");
        if (catalog.FetchedAtUtc == default) errors.Add("Catalog has no fetch timestamp.");

        var cityKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var city in catalog.Cities)
        {
            var cityLabel = $"{city.Name} ({city.WikidataId})";
            if (!cityKeys.Add($"{city.Name}|{city.CountryCode}")) errors.Add($"{cityLabel}: duplicate city.");
            if (string.IsNullOrWhiteSpace(city.Name)) errors.Add("A city has no name.");
            if (city.CountryCode is not { Length: 2 } || !city.CountryCode.All(char.IsAsciiLetterUpper))
                errors.Add($"{cityLabel}: country code must be two uppercase letters.");
            if (!WikidataClient.IsValidQid(city.WikidataId)) errors.Add($"{cityLabel}: invalid city QID.");
            if (city.Latitude is null || city.Longitude is null)
                warnings.Add($"{cityLabel}: no city coordinates, distance-from-centre check skipped.");
            if (city.Routes.Count == 0) errors.Add($"{cityLabel}: city has no routes.");
            if (string.IsNullOrWhiteSpace(city.Description)) errors.Add($"{cityLabel}: city description is missing.");
            else if (city.Description.Length > options.MaxCityDescriptionLength)
                errors.Add($"{cityLabel}: city description is longer than {options.MaxCityDescriptionLength} characters.");
            if (city.Image is null) errors.Add($"{cityLabel}: no free-licensed city photo.");
            else ValidateImage($"{cityLabel} photo", city.Image, errors);

            var slugs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var route in city.Routes)
                ValidateRoute(city, route, options, errors, warnings, seenQids, seenNames, slugs);
        }

        return new ValidationReport(errors, warnings);
    }

    private static void ValidateRoute(
        CatalogCity city,
        CatalogRoute route,
        ValidationOptions options,
        List<string> errors,
        List<string> warnings,
        Dictionary<string, string> seenQids,
        HashSet<(string, string, string)> seenNames,
        HashSet<string> slugs)
    {
        var routeLabel = $"{city.Name}/{route.Slug}";

        if (!slugs.Add(route.Slug)) errors.Add($"{routeLabel}: duplicate route slug in city.");
        if (!ThemeSlugs.Contains(route.Theme)) errors.Add($"{routeLabel}: unknown theme '{route.Theme}'.");
        if (string.IsNullOrWhiteSpace(route.Title) || route.Title.Length > 200)
            errors.Add($"{routeLabel}: title is empty or longer than 200 characters.");
        if (route.Subtitle is { Length: > 250 }) errors.Add($"{routeLabel}: subtitle is longer than 250 characters.");
        if (string.IsNullOrWhiteSpace(route.Description)) errors.Add($"{routeLabel}: description is empty.");
        if (city.NameRu is { Length: > 3 } nameRu && !route.Title.Contains(nameRu[..^1], StringComparison.OrdinalIgnoreCase))
            errors.Add($"{routeLabel}: title must contain the Russian city name '{nameRu}'.");

        if (route.Places.Count < options.MinPlacesPerRoute)
            errors.Add($"{routeLabel}: route has {route.Places.Count} places, at least {options.MinPlacesPerRoute} required.");

        if (route.DistanceMeters is null or <= 0) errors.Add($"{routeLabel}: route distance is missing.");
        if (route.DurationMinutes is null or <= 0) errors.Add($"{routeLabel}: route duration is missing.");
        ValidateImage(routeLabel + " (route image)", route.Image, errors);
        ValidatePath(routeLabel, route, options, errors);

        CatalogPlace? previous = null;
        foreach (var place in route.Places)
        {
            var label = $"{routeLabel}/{place.WikidataId} {place.Name}";
            ValidatePlace(city, place, label, options, errors, warnings);

            if (!seenQids.TryAdd(place.WikidataId, routeLabel))
                errors.Add($"{label}: duplicate Wikidata QID (already used in {seenQids[place.WikidataId]}).");
            if (!seenNames.Add((city.Name, place.Name, place.Address)))
                errors.Add($"{label}: duplicate (city, name, address) - violates the uq_place constraint.");

            if (previous is { Latitude: { } la, Longitude: { } lo } && place.Latitude is { } lb && place.Longitude is { } lc)
            {
                var leg = RouteMetrics.HaversineMeters(la, lo, lb, lc);
                if (leg > options.MaxLegMeters)
                    errors.Add($"{label}: leg from '{previous.Name}' is {leg:F0} m, more than {options.MaxLegMeters:F0} m for a walking route.");
                else if (leg > options.WarnLegMeters)
                    warnings.Add($"{label}: leg from '{previous.Name}' is {leg:F0} m (long walk).");
            }
            previous = place;
        }
    }

    private static void ValidatePath(string label, CatalogRoute route, ValidationOptions options, List<string> errors)
    {
        var stops = PathBuilder.Stops(route);
        var path = route.Path;
        if (path is null)
        {
            if (stops.Count >= 2) errors.Add($"{label}: walking path is missing (run 'paths').");
            return;
        }

        if (path.Coordinates.Count < 2) { errors.Add($"{label}: walking path has fewer than two points."); return; }
        if (path.Coordinates.Any(c => c is not { Length: 2 }
            || c[0] is < -90 or > 90 || c[1] is < -180 or > 180 || (c[0] == 0 && c[1] == 0)))
        {
            errors.Add($"{label}: walking path has a malformed or out-of-range coordinate.");
            return;
        }
        if (string.IsNullOrWhiteSpace(path.Source) || string.IsNullOrWhiteSpace(path.Attribution))
            errors.Add($"{label}: walking path has no source or attribution.");
        if (path.DistanceMeters <= 0 || path.DurationMinutes <= 0)
            errors.Add($"{label}: walking path distance or duration is not positive.");
        if (route.DistanceMeters != path.DistanceMeters || route.DurationMinutes != path.DurationMinutes)
            errors.Add($"{label}: route distance/duration differ from the walking path values.");
        if (stops.Count < 2) return;

        static double Offset(double[] c, (decimal Lat, decimal Lon) s) =>
            RouteMetrics.HaversineMeters((decimal)c[0], (decimal)c[1], s.Lat, s.Lon);
        if (Offset(path.Coordinates[0], stops[0]) > options.MaxPathEndpointOffsetMeters)
            errors.Add($"{label}: walking path starts more than {options.MaxPathEndpointOffsetMeters:F0} m from the first stop.");
        if (Offset(path.Coordinates[^1], stops[^1]) > options.MaxPathEndpointOffsetMeters)
            errors.Add($"{label}: walking path ends more than {options.MaxPathEndpointOffsetMeters:F0} m from the last stop.");

        double straight = 0;
        for (var i = 1; i < stops.Count; i++)
            straight += RouteMetrics.HaversineMeters(stops[i - 1].Lat, stops[i - 1].Lon, stops[i].Lat, stops[i].Lon);
        if (path.DistanceMeters < straight * options.MinPathToStraightRatio)
            errors.Add($"{label}: walking path ({path.DistanceMeters} m) is shorter than the straight line through the stops ({straight:F0} m).");

        if (path.DistanceMeters > 0 && path.DurationMinutes > 0)
        {
            var speed = path.DistanceMeters / 1000.0 / (path.DurationMinutes / 60.0);
            if (speed < options.MinWalkingKmPerHour || speed > options.MaxWalkingKmPerHour)
                errors.Add($"{label}: walking speed {speed:F1} km/h is implausible.");
        }
    }

    private static void ValidatePlace(
        CatalogCity city,
        CatalogPlace place,
        string label,
        ValidationOptions options,
        List<string> errors,
        List<string> warnings)
    {
        if (!WikidataClient.IsValidQid(place.WikidataId)) errors.Add($"{label}: invalid QID.");
        if (string.IsNullOrWhiteSpace(place.Name) || place.Name.Length > 200)
            errors.Add($"{label}: name is empty or longer than 200 characters.");
        if (string.IsNullOrWhiteSpace(place.Description)) errors.Add($"{label}: description is empty.");
        if (string.IsNullOrWhiteSpace(place.Address) || place.Address.Length > 250)
            errors.Add($"{label}: address is empty or longer than 250 characters.");
        if (place.AddressSource is "city" or "wikidata-P131")
            warnings.Add($"{label}: address is only approximate ({place.AddressSource}): '{place.Address}'.");
        if (!Uri.TryCreate(place.SourceUrl, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps)
            errors.Add($"{label}: source URL is missing or not https.");

        if (place.Latitude is not { } lat || place.Longitude is not { } lon)
        {
            errors.Add($"{label}: coordinates are missing.");
        }
        else
        {
            if (lat is < -90 or > 90) errors.Add($"{label}: latitude {lat} is out of range.");
            if (lon is < -180 or > 180) errors.Add($"{label}: longitude {lon} is out of range.");
            if (lat == 0 && lon == 0) errors.Add($"{label}: coordinates are (0, 0).");

            if (city.Latitude is { } cLat && city.Longitude is { } cLon
                && RouteMetrics.HaversineMeters(cLat, cLon, lat, lon) > options.MaxDistanceFromCityMeters)
                errors.Add($"{label}: farther than {options.MaxDistanceFromCityMeters / 1000:F0} km from the city centre.");
        }

        if (place.Image is null) errors.Add($"{label}: no free-licensed image.");
        else ValidateImage(label, place.Image, errors);
    }

    private static void ValidateImage(string label, CatalogImage? image, List<string> errors)
    {
        if (image is null) return;

        if (!LicenseRules.IsFree(image.License))
            errors.Add($"{label}: image license '{image.License}' is not a permitted free license.");
        if (!Uri.TryCreate(image.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
            errors.Add($"{label}: image URL is missing or not https.");
        if (!Uri.TryCreate(image.SourcePageUrl, UriKind.Absolute, out _))
            errors.Add($"{label}: image source page URL is missing.");
        if (string.IsNullOrWhiteSpace(image.Author) && !LicenseRules.AuthorOptional(image.License))
            errors.Add($"{label}: image author is missing but the license '{image.License}' requires attribution.");
        if (image.License.StartsWith("CC BY", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(image.LicenseUrl))
            errors.Add($"{label}: license URL is missing for '{image.License}'.");
    }

    /// <summary>Checks that every place and route of the curated definitions is present in the catalog.</summary>
    public static IReadOnlyList<string> CheckCoverage(RouteDefinitions definitions, Catalog catalog)
    {
        var problems = new List<string>();
        foreach (var city in definitions.Cities)
        {
            var found = catalog.Cities.FirstOrDefault(c => c.WikidataId == city.WikidataId);
            if (found is null) { problems.Add($"{city.Name}: missing in catalog (run fetch)."); continue; }
            foreach (var route in city.Routes)
            {
                var fr = found.Routes.FirstOrDefault(r => r.Slug == route.Slug);
                if (fr is null) { problems.Add($"{city.Name}/{route.Slug}: missing in catalog (run fetch)."); continue; }
                var expected = route.Places.Select(p => p.WikidataId);
                var actual = fr.Places.Select(p => p.WikidataId);
                if (!expected.SequenceEqual(actual))
                    problems.Add($"{city.Name}/{route.Slug}: places differ from routes.json (run fetch).");
            }
        }
        return problems;
    }
}
