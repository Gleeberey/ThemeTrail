using ThemeTrail.DataImporter.Commons;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Tests;

public class CatalogBuilderTests
{
    private static readonly CityDefinition City = new("Vilnius", "LT", "Q216", []);

    private static WikidataEntity Entity(
        string id = "Q1",
        Dictionary<string, string>? labels = null,
        Dictionary<string, string>? sitelinks = null,
        IReadOnlyList<string>? images = null,
        string? address = null, string? street = null, string? house = null, string? district = null,
        decimal? lat = 54.68m, decimal? lon = 25.28m) =>
        new(id, labels ?? new() { ["ru"] = "собор", ["en"] = "Cathedral" }, sitelinks ?? new(),
            lat, lon, images ?? ["A.jpg"], address, street, house, district);

    private static WikidataEntity Labelled(string id, string en) =>
        new(id, new Dictionary<string, string> { ["en"] = en }, new Dictionary<string, string>(), null, null, [], null, null, null, null);

    private static CommonsImageInfo Info(string file, string? license = "CC BY-SA 4.0", string? author = "Author") =>
        new(file, $"https://t/{file}", $"https://o/{file}", $"https://commons.wikimedia.org/wiki/File:{file}", author, license,
            "https://creativecommons.org/licenses/by-sa/4.0");

    [Fact]
    public void ResolveName_PrefersCuratedThenRussianLabelThenRuwikiThenEnglish()
    {
        var def = new PlaceDefinition("Q1", "d");
        Assert.Equal(("Куратор", "curated"), CatalogBuilder.ResolveName(def with { Name = " Куратор " }, Entity()));
        Assert.Equal(("Собор", "wikidata-label-ru"), CatalogBuilder.ResolveName(def, Entity()));

        var noRu = Entity(labels: new() { ["en"] = "Cathedral" }, sitelinks: new() { ["ruwiki"] = "собор (Вильнюс)" });
        Assert.Equal(("Собор", "ruwiki-title"), CatalogBuilder.ResolveName(def, noRu));

        var onlyEn = Entity(labels: new() { ["en"] = "Cathedral" });
        Assert.Equal(("Cathedral", "wikidata-label-en"), CatalogBuilder.ResolveName(def, onlyEn));

        Assert.Throws<InvalidDataException>(() => CatalogBuilder.ResolveName(def, Entity(labels: new())));
    }

    [Fact]
    public void ResolveAddress_FollowsFallbackChain()
    {
        var def = new PlaceDefinition("Q1", "d");
        var refs = new Dictionary<string, WikidataEntity>
        {
            ["Q10"] = Labelled("Q10", "Gedimino Avenue"),
            ["Q20"] = Labelled("Q20", "Old Town"),
            ["Q30"] = Labelled("Q30", "Vilnius"),
        };

        Assert.Equal(("Curated 1", "curated"),
            CatalogBuilder.ResolveAddress(City, def with { Address = "Curated 1" }, Entity(address: "x"), refs));
        Assert.Equal(("Katedros aikštė 1", "wikidata-P6375"),
            CatalogBuilder.ResolveAddress(City, def, Entity(address: "Katedros aikštė 1; Another 2,"), refs));
        Assert.Equal(("Gedimino Avenue 5, Vilnius", "wikidata-P669"),
            CatalogBuilder.ResolveAddress(City, def, Entity(street: "Q10", house: "5", district: "Q20"), refs));
        Assert.Equal(("Gedimino Avenue, Vilnius", "wikidata-P669"),
            CatalogBuilder.ResolveAddress(City, def, Entity(street: "Q10"), refs));
        Assert.Equal(("Old Town, Vilnius", "wikidata-P131"),
            CatalogBuilder.ResolveAddress(City, def, Entity(district: "Q20"), refs));
        Assert.Equal(("Vilnius", "city"),
            CatalogBuilder.ResolveAddress(City, def, Entity(district: "Q30"), refs));
        Assert.Equal(("Vilnius", "city"), CatalogBuilder.ResolveAddress(City, def, Entity(), refs));
    }

    [Fact]
    public void SanitizeAddress_KeepsFirstAddress_TrimsAndLimitsLength()
    {
        Assert.Equal("A 1", CatalogBuilder.SanitizeAddress("  A  1 ,; B 2"));
        Assert.Equal(250, CatalogBuilder.SanitizeAddress(new string('x', 400)).Length);
    }

    [Fact]
    public void ResolveSourceUrl_PrefersRuwikiThenEnwikiThenWikidata()
    {
        Assert.Equal("https://ru.wikipedia.org/wiki/%D0%A1%D0%BE%D0%B1%D0%BE%D1%80_(%D0%92)".Replace("(", "%28").Replace(")", "%29"),
            CatalogBuilder.ResolveSourceUrl(Entity(sitelinks: new() { ["ruwiki"] = "Собор (В)", ["enwiki"] = "Cathedral" })));
        Assert.Equal("https://en.wikipedia.org/wiki/Vilnius_Cathedral",
            CatalogBuilder.ResolveSourceUrl(Entity(sitelinks: new() { ["enwiki"] = "Vilnius Cathedral" })));
        Assert.Equal("https://www.wikidata.org/wiki/Q1", CatalogBuilder.ResolveSourceUrl(Entity()));
    }

    [Fact]
    public void ResolveImage_SkipsNonFreeCandidates_AndUsesTheFirstFreeOne()
    {
        var def = new PlaceDefinition("Q1", "d");
        var entity = Entity(images: ["Bad.jpg", "Good.jpg"]);
        var images = new Dictionary<string, CommonsImageInfo>
        {
            ["Bad.jpg"] = Info("Bad.jpg", "FAL"),
            ["Good.jpg"] = Info("Good.jpg"),
        };

        var image = CatalogBuilder.ResolveImage(def, entity, images);

        Assert.NotNull(image);
        Assert.Equal("Good.jpg", image!.FileName);
        Assert.Equal("https://t/Good.jpg", image.Url);
        Assert.Equal("CC BY-SA 4.0", image.License);
        Assert.Equal("Author", image.Author);
    }

    [Fact]
    public void ResolveImage_ReturnsNull_WhenNothingFree()
    {
        var def = new PlaceDefinition("Q1", "d");
        var images = new Dictionary<string, CommonsImageInfo> { ["A.jpg"] = Info("A.jpg", "FAL") };
        Assert.Null(CatalogBuilder.ResolveImage(def, Entity(), images));
        Assert.Null(CatalogBuilder.ResolveImage(def, Entity(images: []), images));
        Assert.Null(CatalogBuilder.ResolveImage(def, Entity(), new Dictionary<string, CommonsImageInfo>()));
    }

    [Fact]
    public void ImageCandidates_CuratedOverrideReplacesWikidataImages()
    {
        var def = new PlaceDefinition("Q1", "d", ImageFile: "File:my_image.jpg");
        Assert.Equal(["My image.jpg"], CatalogBuilder.ImageCandidates(def, Entity(images: ["A.jpg", "B.jpg"])));
        Assert.Equal(["A.jpg", "B.jpg"], CatalogBuilder.ImageCandidates(new PlaceDefinition("Q1", "d"), Entity(images: ["A.jpg", "B.jpg"])));
    }

    [Fact]
    public void Build_ProducesCatalogWithMetricsCoverAndLegacyPointer()
    {
        var legacy = new LegacyPlaceMatch("Старое", "Адрес 1");
        var definitions = new RouteDefinitions(1,
        [
            new CityDefinition("Vilnius", "LT", "Q216",
            [
                new RouteDefinition("history", "history", "Исторический Вильнюс", null, "Описание",
                [
                    new PlaceDefinition("Q1", "Первое", Legacy: legacy, Address: "Addr 1"),
                    new PlaceDefinition("Q2", "Второе", Address: "Addr 2"),
                ]),
            ]),
        ]);
        var entities = new Dictionary<string, WikidataEntity>
        {
            ["Q216"] = Entity("Q216", new() { ["ru"] = "Вильнюс" }, images: [], lat: 54.687m, lon: 25.28m),
            ["Q1"] = Entity("Q1", lat: 54.68m, lon: 25.28m),
            ["Q2"] = Entity("Q2", new() { ["ru"] = "музей" }, images: ["B.jpg"], lat: 54.69m, lon: 25.29m),
        };
        var images = new Dictionary<string, CommonsImageInfo> { ["A.jpg"] = Info("A.jpg"), ["B.jpg"] = Info("B.jpg") };
        var at = DateTimeOffset.Parse("2026-12-07T10:00:00Z");

        var catalog = CatalogBuilder.Build(definitions, entities, new Dictionary<string, WikidataEntity>(), images, at);

        Assert.Equal(at, catalog.FetchedAtUtc);
        var city = Assert.Single(catalog.Cities);
        Assert.Equal("Вильнюс", city.NameRu);
        var route = Assert.Single(city.Routes);
        Assert.Equal(2, route.Places.Count);
        Assert.Equal(legacy, route.Places[0].Legacy);
        Assert.Equal("A.jpg", route.Image!.FileName);
        Assert.True(route.DistanceMeters > 0);
        Assert.True(route.DurationMinutes >= 20);
        Assert.Equal("https://www.wikidata.org/wiki/Q1", route.Places[0].WikidataUrl);
    }

    [Fact]
    public void Build_CityProfile_UsesCuratedPhotoOverrideAndTrimmedDescription()
    {
        var definitions = new RouteDefinitions(1,
        [
            new CityDefinition("Vilnius", "LT", "Q216", [], "  Столица Литвы.  ", "File:city_view.jpg"),
            new CityDefinition("Riga", "LV", "Q1773", []),
        ]);
        var entities = new Dictionary<string, WikidataEntity>
        {
            ["Q216"] = Entity("Q216", new() { ["ru"] = "Вильнюс" }, images: ["P18.jpg"], lat: 54.687157m, lon: 25.279652m),
            ["Q1773"] = Entity("Q1773", new() { ["ru"] = "Рига" }, images: ["Riga.jpg"], lat: 56.9489m, lon: 24.1064m),
        };
        var images = new Dictionary<string, CommonsImageInfo>
        {
            ["City view.jpg"] = Info("City view.jpg"),
            ["P18.jpg"] = Info("P18.jpg"),
            ["Riga.jpg"] = Info("Riga.jpg"),
        };

        var catalog = CatalogBuilder.Build(definitions, entities, new Dictionary<string, WikidataEntity>(), images, DateTimeOffset.UnixEpoch);

        var vilnius = catalog.Cities[0];
        Assert.Equal("Столица Литвы.", vilnius.Description);
        Assert.Equal("City view.jpg", vilnius.Image!.FileName);
        Assert.Equal(54.687157m, vilnius.Latitude);
        var riga = catalog.Cities[1];
        Assert.Null(riga.Description);
        Assert.Equal("Riga.jpg", riga.Image!.FileName);
    }

    [Fact]
    public void CityImageCandidates_OverrideAloneOtherwiseEveryP18()
    {
        Assert.Equal(["A b.jpg"], CatalogBuilder.CityImageCandidates(
            new CityDefinition("X", "XX", "Q1", [], ImageFile: "a_b.jpg"), Entity(images: ["C.jpg"])));
        Assert.Equal(["C.jpg", "D.jpg"], CatalogBuilder.CityImageCandidates(
            new CityDefinition("X", "XX", "Q1", []), Entity(images: ["C.jpg", "D.jpg"])));
    }

    [Fact]
    public void Build_CityPhotoWithNonFreeLicense_IsSkipped()
    {
        var definitions = new RouteDefinitions(1, [new CityDefinition("Vilnius", "LT", "Q216", [], "Описание")]);
        var entities = new Dictionary<string, WikidataEntity> { ["Q216"] = Entity("Q216", images: ["Fair.jpg"]) };
        var images = new Dictionary<string, CommonsImageInfo> { ["Fair.jpg"] = Info("Fair.jpg", license: "Fair use") };

        var city = Assert.Single(CatalogBuilder.Build(definitions, entities, new Dictionary<string, WikidataEntity>(), images, DateTimeOffset.UnixEpoch).Cities);

        Assert.Null(city.Image);
    }

    [Fact]
    public void BuildPlace_MissingEntity_Throws() =>
        Assert.Throws<InvalidDataException>(() =>
            CatalogBuilder.BuildPlace(City, new PlaceDefinition("Q404", "d"),
                new Dictionary<string, WikidataEntity>(), new Dictionary<string, WikidataEntity>(),
                new Dictionary<string, CommonsImageInfo>()));
}

public class RouteMetricsTests
{
    [Fact]
    public void Haversine_KnownDistance()
    {
        // Gediminas' Tower to Vilnius Cathedral is roughly 200-300 m.
        var d = RouteMetrics.HaversineMeters(54.6869m, 25.2907m, 54.6856m, 25.2877m);
        Assert.InRange(d, 150, 350);
        Assert.Equal(0, RouteMetrics.HaversineMeters(54m, 25m, 54m, 25m), 6);
    }

    [Fact]
    public void EstimateDistance_ScalesStraightLegsByDetourFactor()
    {
        var stops = new List<(decimal, decimal)> { (54.0m, 25.0m), (54.01m, 25.0m) };
        var straight = RouteMetrics.HaversineMeters(54.0m, 25.0m, 54.01m, 25.0m);
        var distance = RouteMetrics.EstimateDistanceMeters(stops)!.Value;
        Assert.InRange(distance, straight * 1.3 - 10, straight * 1.3 + 10);
        Assert.Equal(0, distance % 10);
        Assert.Null(RouteMetrics.EstimateDistanceMeters([(54m, 25m)]));
    }

    [Theory]
    [InlineData(0, 1, 10)]
    [InlineData(800, 4, 50)]
    [InlineData(4000, 5, 100)]
    public void EstimateDuration_AddsTimePerStop_RoundedToFiveMinutes(int meters, int stops, int expected) =>
        Assert.Equal(expected, RouteMetrics.EstimateDurationMinutes(meters, stops));
}
