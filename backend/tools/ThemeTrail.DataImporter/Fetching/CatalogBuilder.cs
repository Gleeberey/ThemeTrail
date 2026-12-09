using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Fetching;

/// <summary>Pure mapping from curated definitions plus fetched Wikidata/Commons data to the catalog.</summary>
public static class CatalogBuilder
{
    public const string Generator = "ThemeTrail.DataImporter fetch";

    public static Catalog Build(
        RouteDefinitions definitions,
        IReadOnlyDictionary<string, WikidataEntity> entities,
        IReadOnlyDictionary<string, WikidataEntity> referencedLabels,
        IReadOnlyDictionary<string, CommonsImageInfo> images,
        DateTimeOffset fetchedAtUtc)
    {
        var cities = new List<CatalogCity>();
        foreach (var city in definitions.Cities)
        {
            entities.TryGetValue(city.WikidataId, out var cityEntity);
            var routes = city.Routes.Select(route => BuildRoute(city, route, entities, referencedLabels, images)).ToList();
            cities.Add(new CatalogCity(
                city.Name,
                cityEntity?.Label("ru"),
                city.CountryCode,
                city.WikidataId,
                cityEntity?.Latitude,
                cityEntity?.Longitude,
                routes,
                string.IsNullOrWhiteSpace(city.Description) ? null : city.Description.Trim(),
                cityEntity is null ? null : ResolveImage(CityImageCandidates(city, cityEntity), images)));
        }
        return new Catalog(1, fetchedAtUtc, Generator, cities);
    }

    private static CatalogRoute BuildRoute(
        CityDefinition city,
        RouteDefinition route,
        IReadOnlyDictionary<string, WikidataEntity> entities,
        IReadOnlyDictionary<string, WikidataEntity> referencedLabels,
        IReadOnlyDictionary<string, CommonsImageInfo> images)
    {
        var places = route.Places
            .Select(p => BuildPlace(city, p, entities, referencedLabels, images))
            .ToList();

        var stops = places
            .Where(p => p.Latitude is not null && p.Longitude is not null)
            .Select(p => (p.Latitude!.Value, p.Longitude!.Value))
            .ToList();
        var distance = RouteMetrics.EstimateDistanceMeters(stops);
        var duration = distance is { } d ? RouteMetrics.EstimateDurationMinutes(d, places.Count) : (int?)null;

        // The route cover is the image of its first stop that has one; attribution travels with it.
        var cover = places.Select(p => p.Image).FirstOrDefault(i => i is not null);

        return new CatalogRoute(
            route.Slug, route.Theme, route.Title, route.Subtitle, route.Description,
            distance, duration, cover, places);
    }

    public static CatalogPlace BuildPlace(
        CityDefinition city,
        PlaceDefinition definition,
        IReadOnlyDictionary<string, WikidataEntity> entities,
        IReadOnlyDictionary<string, WikidataEntity> referencedLabels,
        IReadOnlyDictionary<string, CommonsImageInfo> images)
    {
        if (!entities.TryGetValue(definition.WikidataId, out var entity))
            throw new InvalidDataException($"Wikidata item {definition.WikidataId} was not returned by the API.");

        var (name, nameSource) = ResolveName(definition, entity);
        var (address, addressSource) = ResolveAddress(city, definition, entity, referencedLabels);

        return new CatalogPlace(
            entity.Id,
            name,
            nameSource,
            definition.Description,
            address,
            addressSource,
            entity.Latitude,
            entity.Longitude,
            ResolveSourceUrl(entity),
            WikidataUrl(entity.Id),
            ResolveImage(definition, entity, images),
            definition.Legacy);
    }

    public static string WikidataUrl(string id) => $"https://www.wikidata.org/wiki/{id}";

    public static (string Name, string Source) ResolveName(PlaceDefinition definition, WikidataEntity entity)
    {
        if (!string.IsNullOrWhiteSpace(definition.Name)) return (definition.Name.Trim(), "curated");
        if (entity.Label("ru") is { } ru) return (UpperFirst(ru), "wikidata-label-ru");
        if (entity.SitelinkTitles.TryGetValue("ruwiki", out var title))
            return (UpperFirst(StripDisambiguation(title)), "ruwiki-title");
        if (entity.Label("en") is { } en) return (en, "wikidata-label-en");
        throw new InvalidDataException($"{entity.Id} has no usable label.");
    }

    public static string StripDisambiguation(string title)
    {
        var index = title.IndexOf(" (", StringComparison.Ordinal);
        return index > 0 ? title[..index] : title;
    }

    public static string UpperFirst(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    public static (string Address, string Source) ResolveAddress(
        CityDefinition city,
        PlaceDefinition definition,
        WikidataEntity entity,
        IReadOnlyDictionary<string, WikidataEntity> referencedLabels)
    {
        if (!string.IsNullOrWhiteSpace(definition.Address)) return (definition.Address.Trim(), "curated");
        if (!string.IsNullOrWhiteSpace(entity.StreetAddress)) return (SanitizeAddress(entity.StreetAddress), "wikidata-P6375");

        if (entity.StreetId is { } streetId && referencedLabels.TryGetValue(streetId, out var street)
            && (street.Label("en") ?? street.Label("ru")) is { } streetName)
        {
            var text = string.IsNullOrWhiteSpace(entity.HouseNumber) ? streetName : $"{streetName} {entity.HouseNumber}";
            return ($"{text}, {city.Name}", "wikidata-P669");
        }

        if (entity.DistrictId is { } districtId && referencedLabels.TryGetValue(districtId, out var district)
            && (district.Label("en") ?? district.Label("ru")) is { } districtName
            && !string.Equals(districtName, city.Name, StringComparison.OrdinalIgnoreCase))
            return ($"{districtName}, {city.Name}", "wikidata-P131");

        return (city.Name, "city");
    }

    /// <summary>Keeps the first address when several are listed, drops stray commas and limits the length.</summary>
    public static string SanitizeAddress(string address)
    {
        var first = address.Split(';')[0];
        first = System.Text.RegularExpressions.Regex.Replace(first, @"\s+", " ").Trim().Trim(',').Trim();
        return first.Length <= 250 ? first : first[..250].TrimEnd();
    }

    public static string ResolveSourceUrl(WikidataEntity entity)
    {
        if (entity.SitelinkTitles.TryGetValue("ruwiki", out var ru)) return WikipediaUrl("ru", ru);
        if (entity.SitelinkTitles.TryGetValue("enwiki", out var en)) return WikipediaUrl("en", en);
        return WikidataUrl(entity.Id);
    }

    public static string WikipediaUrl(string language, string title) =>
        $"https://{language}.wikipedia.org/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}";

    /// <summary>Commons files to consider, best first: the curated override alone, otherwise every P18 value.</summary>
    public static IReadOnlyList<string> ImageCandidates(PlaceDefinition definition, WikidataEntity entity) =>
        !string.IsNullOrWhiteSpace(definition.ImageFile)
            ? [CommonsParser.NormalizeTitle(definition.ImageFile)]
            : entity.ImageFiles.Select(CommonsParser.NormalizeTitle).ToList();

    /// <summary>City photo candidates, best first: the curated override alone, otherwise every P18 value.</summary>
    public static IReadOnlyList<string> CityImageCandidates(CityDefinition city, WikidataEntity entity) =>
        !string.IsNullOrWhiteSpace(city.ImageFile)
            ? [CommonsParser.NormalizeTitle(city.ImageFile)]
            : entity.ImageFiles.Select(CommonsParser.NormalizeTitle).ToList();

    public static CatalogImage? ResolveImage(
        PlaceDefinition definition,
        WikidataEntity entity,
        IReadOnlyDictionary<string, CommonsImageInfo> images) =>
        ResolveImage(ImageCandidates(definition, entity), images);

    public static CatalogImage? ResolveImage(
        IReadOnlyList<string> candidates,
        IReadOnlyDictionary<string, CommonsImageInfo> images)
    {
        // First candidate that exists on Commons and carries a free license.
        var info = candidates
            .Select(file => images.TryGetValue(file, out var found) ? found : null)
            .FirstOrDefault(found => found is not null && LicenseRules.IsFree(found.LicenseShortName));
        if (info is null) return null;

        return new CatalogImage(
            info.FileName,
            info.ThumbnailUrl ?? info.OriginalUrl ?? "",
            info.DescriptionUrl ?? $"https://commons.wikimedia.org/wiki/File:{Uri.EscapeDataString(info.FileName.Replace(' ', '_'))}",
            info.Author,
            info.LicenseShortName!,
            info.LicenseUrl);
    }
}
