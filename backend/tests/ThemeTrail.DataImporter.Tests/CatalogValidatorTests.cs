using ThemeTrail.DataImporter.Models;
using ThemeTrail.DataImporter.Validation;

namespace ThemeTrail.DataImporter.Tests;

public class CatalogValidatorTests
{
    private static ValidationReport Validate(Catalog catalog) => CatalogValidator.Validate(catalog);

    private static Catalog WithPlaces(params CatalogPlace[] places) =>
        Samples.Catalog(Samples.Route("history", places));

    [Fact]
    public void ValidCatalog_HasNoErrorsOrWarnings()
    {
        var report = Validate(Samples.ValidCatalog());
        Assert.True(report.IsValid, string.Join("; ", report.Errors));
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public void CityWithoutDescription_IsRejected()
    {
        var catalog = Samples.ValidCatalog();
        catalog = catalog with { Cities = [catalog.Cities[0] with { Description = "  " }] };
        Assert.Contains(Validate(catalog).Errors, e => e.Contains("city description is missing"));
    }

    [Fact]
    public void CityDescriptionAboveLimit_IsRejected()
    {
        var catalog = Samples.ValidCatalog();
        catalog = catalog with { Cities = [catalog.Cities[0] with { Description = new string('а', 1201) }] };
        Assert.Contains(Validate(catalog).Errors, e => e.Contains("longer than 1200 characters"));
    }

    [Fact]
    public void CityWithoutPhoto_IsRejected()
    {
        var catalog = Samples.ValidCatalog();
        catalog = catalog with { Cities = [catalog.Cities[0] with { Image = null }] };
        Assert.Contains(Validate(catalog).Errors, e => e.Contains("no free-licensed city photo"));
    }

    [Fact]
    public void CityPhotoWithNonFreeLicense_IsRejected()
    {
        var catalog = Samples.ValidCatalog();
        catalog = catalog with { Cities = [catalog.Cities[0] with { Image = Samples.Image(license: "All rights reserved") }] };
        Assert.Contains(Validate(catalog).Errors, e => e.Contains("photo: image license 'All rights reserved'"));
    }

    [Fact]
    public void RouteWithFewerThanThreePlaces_IsRejected()
    {
        var report = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2")));
        Assert.Contains(report.Errors, e => e.Contains("at least 3 required"));
    }

    [Fact]
    public void DuplicateQids_AreRejected_AcrossRoutes()
    {
        var catalog = Samples.Catalog(
            Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2"), Samples.Place("Q3")),
            Samples.Route("heritage", Samples.Place("Q4"), Samples.Place("Q5"), Samples.Place("Q1", name: "Other")));
        Assert.Contains(Validate(catalog).Errors, e => e.Contains("duplicate Wikidata QID"));
    }

    [Fact]
    public void DuplicateNameAndAddress_ViolatesUniqueConstraint()
    {
        var p = Samples.Place("Q1");
        var report = Validate(WithPlaces(p, p with { WikidataId = "Q2" }, Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("uq_place"));
    }

    [Theory]
    [InlineData(null, 25.0)]
    [InlineData(54.0, null)]
    public void MissingCoordinates_AreRejected(double? lat, double? lon)
    {
        var broken = Samples.Place("Q2", lat is null ? null : (decimal)lat, lon is null ? null : (decimal)lon);
        var report = Validate(WithPlaces(Samples.Place("Q1"), broken, Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("coordinates are missing"));
    }

    [Theory]
    [InlineData(91, 25)]
    [InlineData(-91, 25)]
    [InlineData(54, 181)]
    [InlineData(54, -181)]
    public void OutOfRangeCoordinates_AreRejected(double lat, double lon)
    {
        var report = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2", (decimal)lat, (decimal)lon), Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("out of range"));
    }

    [Fact]
    public void ZeroZeroCoordinates_AreRejected()
    {
        var report = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2", 0, 0), Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("(0, 0)"));
    }

    [Fact]
    public void PlaceFarFromCity_IsRejected()
    {
        var report = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2", 52.5m, 13.4m), Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("from the city centre"));
    }

    [Fact]
    public void LegLongerThanThreeKilometres_IsRejected_AndTwoKilometresWarns()
    {
        var far = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2", 54.68m, 25.35m), Samples.Place("Q3", 54.68m, 25.351m)));
        Assert.Contains(far.Errors, e => e.Contains("for a walking route"));

        var longWalk = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2", 54.68m, 25.315m), Samples.Place("Q3", 54.68m, 25.316m)));
        Assert.True(longWalk.IsValid, string.Join("; ", longWalk.Errors));
        Assert.Contains(longWalk.Warnings, w => w.Contains("long walk"));
    }

    [Theory]
    [InlineData("CC BY-NC 4.0")]
    [InlineData("FAL")]
    [InlineData("All rights reserved")]
    public void NonFreeImageLicense_IsRejected(string license)
    {
        var bad = Samples.Place("Q2", image: Samples.Image(license));
        var report = Validate(WithPlaces(Samples.Place("Q1"), bad, Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("not a permitted free license"));
    }

    [Fact]
    public void MissingImage_IsRejected()
    {
        var report = Validate(WithPlaces(Samples.Place("Q1"), Samples.Place("Q2") with { Image = null }, Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("no free-licensed image"));
    }

    [Fact]
    public void Attribution_RequiresAuthorExceptForPublicDomain()
    {
        var needsAuthor = Validate(WithPlaces(Samples.Place("Q1", image: Samples.Image("CC BY 4.0", null)), Samples.Place("Q2"), Samples.Place("Q3")));
        Assert.Contains(needsAuthor.Errors, e => e.Contains("author is missing"));

        var publicDomain = Validate(WithPlaces(
            Samples.Place("Q1", image: Samples.Image("Public domain", null) with { LicenseUrl = null }), Samples.Place("Q2"), Samples.Place("Q3")));
        Assert.True(publicDomain.IsValid, string.Join("; ", publicDomain.Errors));
    }

    [Fact]
    public void CcLicense_RequiresLicenseUrl_AndImagesMustBeHttps()
    {
        var noUrl = Samples.Image() with { LicenseUrl = null, Url = "http://insecure/x.jpg" };
        var report = Validate(WithPlaces(Samples.Place("Q1", image: noUrl), Samples.Place("Q2"), Samples.Place("Q3")));
        Assert.Contains(report.Errors, e => e.Contains("license URL is missing"));
        Assert.Contains(report.Errors, e => e.Contains("image URL is missing or not https"));
    }

    [Fact]
    public void RouteTitle_MustContainRussianCityName()
    {
        var route = Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2"), Samples.Place("Q3")) with { Title = "Просто маршрут" };
        Assert.Contains(Validate(Samples.Catalog(route)).Errors, e => e.Contains("Russian city name"));
    }

    [Fact]
    public void StructuralProblems_AreReported()
    {
        var route = Samples.Route("history", Samples.Place("Q1"), Samples.Place("Q2"), Samples.Place("Q3")) with
        {
            Theme = "unknown",
            Description = " ",
            DistanceMeters = null,
            DurationMinutes = null,
        };
        var catalog = new Catalog(1, default, "t",
        [
            new CatalogCity("Vilnius", "Вильнюс", "lt", "Q216", null, null, [route, route]),
            new CatalogCity("Vilnius", "Вильнюс", "lt", "216", 54m, 25m, []),
        ]);

        var errors = Validate(catalog).Errors;
        Assert.Contains(errors, e => e.Contains("no fetch timestamp"));
        Assert.Contains(errors, e => e.Contains("country code"));
        Assert.Contains(errors, e => e.Contains("duplicate route slug"));
        Assert.Contains(errors, e => e.Contains("unknown theme"));
        Assert.Contains(errors, e => e.Contains("description is empty"));
        Assert.Contains(errors, e => e.Contains("distance is missing"));
        Assert.Contains(errors, e => e.Contains("duration is missing"));
        Assert.Contains(errors, e => e.Contains("duplicate city"));
        Assert.Contains(errors, e => e.Contains("invalid city QID"));
        Assert.Contains(errors, e => e.Contains("has no routes"));
        Assert.Contains(Validate(catalog).Warnings, w => w.Contains("no city coordinates"));
    }

    [Fact]
    public void EmptyCatalog_IsRejected() =>
        Assert.Contains(Validate(new Catalog(1, DateTimeOffset.UtcNow, "t", [])).Errors, e => e.Contains("no cities"));

    [Fact]
    public void PlaceFieldProblems_AreReported()
    {
        var bad = new CatalogPlace("X1", "", "n", "", "", "city", 54m, 25m, "http://x", "w", Samples.Image(), null);
        var errors = Validate(WithPlaces(Samples.Place("Q1"), bad, Samples.Place("Q3"))).Errors;
        Assert.Contains(errors, e => e.Contains("invalid QID"));
        Assert.Contains(errors, e => e.Contains("name is empty"));
        Assert.Contains(errors, e => e.Contains("description is empty"));
        Assert.Contains(errors, e => e.Contains("address is empty"));
        Assert.Contains(errors, e => e.Contains("source URL"));
        Assert.Contains(Validate(WithPlaces(Samples.Place("Q1"), bad, Samples.Place("Q3"))).Warnings, w => w.Contains("approximate"));
    }

    [Fact]
    public void CheckCoverage_DetectsMissingOrReorderedPlaces()
    {
        var definitions = new RouteDefinitions(1,
        [
            new CityDefinition("Vilnius", "LT", "Q216",
            [
                new RouteDefinition("history", "history", "t", null, "d",
                    [new PlaceDefinition("Q1", "d"), new PlaceDefinition("Q2", "d"), new PlaceDefinition("Q3", "d")]),
                new RouteDefinition("heritage", "heritage", "t", null, "d", []),
            ]),
            new CityDefinition("Riga", "LV", "Q1773", []),
        ]);

        Assert.Empty(CatalogValidator.CheckCoverage(
            new RouteDefinitions(1, [definitions.Cities[0] with { Routes = [definitions.Cities[0].Routes[0]] }]), Samples.ValidCatalog()));

        var problems = CatalogValidator.CheckCoverage(definitions, Samples.ValidCatalog());
        Assert.Contains(problems, p => p.Contains("Vilnius/heritage") && p.Contains("missing"));
        Assert.Contains(problems, p => p.Contains("Riga") && p.Contains("missing"));

        var reordered = definitions with
        {
            Cities = [definitions.Cities[0] with { Routes = [definitions.Cities[0].Routes[0] with
            { Places = [new PlaceDefinition("Q2", "d"), new PlaceDefinition("Q1", "d"), new PlaceDefinition("Q3", "d")] }] }]
        };
        Assert.Contains(CatalogValidator.CheckCoverage(reordered, Samples.ValidCatalog()), p => p.Contains("places differ"));
    }
}
