using ThemeTrail.DataImporter.Importing;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace ThemeTrail.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class CitiesAndThemesTests(TestEnvironment env) : ApiTestBase(env)
{
    [Fact]
    public async Task Cities_ReturnsAllCatalogCities()
    {
        var r = await Client.GetAsync("/api/cities");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("application/json", r.Content.Headers.ContentType?.ToString());
        var j = await Json(r);
        Assert.Equal(TestEnvironment.CityCount, j.GetArrayLength());
        // Cities are listed alphabetically; ids follow the import order (Vilnius first, it pre-existed).
        var byName = j.EnumerateArray().ToDictionary(e => e.GetProperty("name").GetString() ?? string.Empty);
        Assert.Equal(
            Env.Catalog.Cities.Select(c => c.Name).Order(StringComparer.Ordinal).ToArray(),
            byName.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Subset(byName.Keys.ToHashSet(), new HashSet<string> { "Amsterdam", "Białystok", "Lisbon", "Munich", "Venice", "Zurich" });
        Assert.Equal(1, byName["Vilnius"].GetProperty("id").GetInt32());
        Assert.Equal("LT", byName["Vilnius"].GetProperty("countryCode").GetString());
        Assert.Equal("PL", byName["Kraków"].GetProperty("countryCode").GetString());
        Assert.Equal("FR", byName["Paris"].GetProperty("countryCode").GetString());
    }

    [Fact]
    public async Task Themes_ReturnsThreeThemes()
    {
        var j = await Json(await Client.GetAsync("/api/themes"));
        Assert.Equal(new[] { 1, 2, 3 }, Ids(j));
        Assert.Equal(["history", "architecture", "heritage"],
            j.EnumerateArray().Select(e => e.GetProperty("slug").GetString() ?? string.Empty).ToArray());
        // Theme names are city independent since migration 001.
        Assert.Equal(["История", "Архитектура", "Наследие и память"],
            j.EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToArray());
    }

    [Theory]
    [InlineData("history", 1)]
    [InlineData("architecture", 2)]
    [InlineData("heritage", 3)]
    public async Task ThemeBySlug_ReturnsTheme(string slug, int id)
    {
        var r = await Client.GetAsync($"/api/themes/{slug}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.Equal(id, j.GetProperty("id").GetInt32());
        Assert.Equal(slug, j.GetProperty("slug").GetString());
    }

    [Fact]
    public async Task ThemeBySlug_Unknown_Returns404Problem()
        => await AssertProblem(await Client.GetAsync("/api/themes/no-such-theme"), 404);

    [Fact]
    public async Task ThemeBySlug_TooLong_Returns400()
        => await AssertProblem(await Client.GetAsync("/api/themes/" + new string('a', 101)), 400, hasErrors: true);
}

[Collection(DatabaseCollection.Name)]
public class RoutesTests(TestEnvironment env) : ApiTestBase(env)
{
    private async Task<int[]> RouteIds(string query)
    {
        var r = await Client.GetAsync("/api/routes" + query);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return Ids(await Json(r));
    }

    [Fact]
    public async Task Routes_ReturnsAllRoutesWithContiguouslyOrderedPlaces()
    {
        var j = await Json(await Client.GetAsync("/api/routes"));
        Assert.Equal(Enumerable.Range(1, TestEnvironment.RouteCount).ToArray(), Ids(j));
        foreach (var route in j.EnumerateArray())
        {
            var orders = route.GetProperty("places").EnumerateArray()
                .Select(p => p.GetProperty("visitOrder").GetInt32()).ToArray();
            Assert.True(orders.Length >= 3);
            Assert.Equal(Enumerable.Range(1, orders.Length).ToArray(), orders);
        }
    }

    [Fact]
    public async Task Cities_CarryTheImportedProfileWithAttributedPhoto()
    {
        var j = await Json(await Client.GetAsync("/api/cities"));
        foreach (var city in j.EnumerateArray())
        {
            var name = city.GetProperty("name").GetString();
            var expected = Env.Catalog.Cities.Single(c => c.Name == name);
            Assert.Equal(expected.NameRu, city.GetProperty("nameRu").GetString());
            Assert.Equal(expected.Description, city.GetProperty("description").GetString());
            Assert.Equal(Math.Round(expected.Latitude!.Value, 6), city.GetProperty("latitude").GetDecimal());
            Assert.Equal(Math.Round(expected.Longitude!.Value, 6), city.GetProperty("longitude").GetDecimal());
            Assert.StartsWith("https://", city.GetProperty("imageUrl").GetString());
            var attribution = city.GetProperty("imageAttribution");
            Assert.Equal(expected.Image!.License, attribution.GetProperty("license").GetString());
            Assert.StartsWith("https://commons.wikimedia.org/", attribution.GetProperty("sourceUrl").GetString());
        }
    }

    [Fact]
    public async Task Routes_EveryCityHasAtMostOneRoutePerTheme_AsCurated()
    {
        var j = await Json(await Client.GetAsync("/api/routes"));
        var byCity = j.EnumerateArray().GroupBy(r => r.GetProperty("cityName").GetString()!).ToList();
        Assert.Equal(TestEnvironment.CityCount, byCity.Count);
        foreach (var city in byCity)
        {
            var themes = city.Select(r => r.GetProperty("themeSlug").GetString()).ToArray();
            Assert.Equal(themes.Length, themes.Distinct().Count());
            Assert.Equal(
                Env.Catalog.Cities.Single(c => c.Name == city.Key).Routes.Select(r => r.Theme).Order().ToArray(),
                themes.Order().ToArray());
            Assert.Contains("history", themes);
        }
        // Route titles carry the (Russian) city name.
        Assert.Contains("Вильнюс", j[0].GetProperty("title").GetString());
        Assert.Contains(j.EnumerateArray(), r => r.GetProperty("title").GetString()!.Contains("Париж"));
        Assert.Contains(j.EnumerateArray(), r => r.GetProperty("title").GetString()!.Contains("Лиссабон"));
    }

    [Fact]
    public async Task Routes_ExposeEnrichedPlaceAndRouteFields()
    {
        var j = await Json(await Client.GetAsync("/api/routes/4")); // Warsaw, history
        Assert.Equal("Warsaw", j.GetProperty("cityName").GetString());
        Assert.True(j.GetProperty("distanceMeters").GetInt32() > 0);
        Assert.True(j.GetProperty("durationMinutes").GetInt32() > 0);
        var routeImage = j.GetProperty("imageAttribution");
        Assert.False(string.IsNullOrEmpty(routeImage.GetProperty("license").GetString()));
        Assert.StartsWith("https://commons.wikimedia.org/", routeImage.GetProperty("sourceUrl").GetString());
        Assert.StartsWith("https://", j.GetProperty("imageUrl").GetString());

        foreach (var place in j.GetProperty("places").EnumerateArray())
        {
            Assert.Matches("^Q[1-9][0-9]*$", place.GetProperty("wikidataId").GetString());
            Assert.InRange(place.GetProperty("latitude").GetDecimal(), 52.0m, 52.5m);   // all stops are in Warsaw
            Assert.InRange(place.GetProperty("longitude").GetDecimal(), 20.8m, 21.3m);
            Assert.StartsWith("https://", place.GetProperty("sourceUrl").GetString());
            var attribution = place.GetProperty("imageAttribution");
            Assert.False(string.IsNullOrEmpty(attribution.GetProperty("license").GetString()));
            Assert.StartsWith("https://commons.wikimedia.org/wiki/File:", attribution.GetProperty("sourceUrl").GetString());
        }
    }

    [Fact]
    public async Task RouteDetail_ContainsTheWalkingPath()
    {
        var expected = Env.Catalog.Cities[0].Routes[0];   // Vilnius, history: route id 1
        var j = await Json(await Client.GetAsync("/api/routes/1"));

        var path = j.GetProperty("path");
        var coordinates = path.GetProperty("coordinates");
        Assert.Equal(expected.Path!.Coordinates.Count, coordinates.GetArrayLength());
        Assert.Equal(2, coordinates[0].GetArrayLength());
        Assert.Equal(expected.Path.Coordinates[0][0], coordinates[0][0].GetDouble(), 6);   // [latitude, longitude]
        Assert.Equal(expected.Path.Coordinates[0][1], coordinates[0][1].GetDouble(), 6);
        Assert.InRange(coordinates[0][0].GetDouble(), 54.5, 54.9);
        Assert.InRange(coordinates[0][1].GetDouble(), 25.0, 25.6);
        Assert.Equal(expected.Path.DistanceMeters, path.GetProperty("distanceMeters").GetInt32());
        Assert.Equal(expected.Path.DurationMinutes, path.GetProperty("durationMinutes").GetInt32());
        Assert.Equal(path.GetProperty("distanceMeters").GetInt32(), j.GetProperty("distanceMeters").GetInt32());
        Assert.Equal(path.GetProperty("durationMinutes").GetInt32(), j.GetProperty("durationMinutes").GetInt32());
        Assert.Equal("osrm-foot", path.GetProperty("source").GetString());
        Assert.Contains("OpenStreetMap", path.GetProperty("attribution").GetString());
    }

    [Fact]
    public async Task RouteList_DoesNotIncludeThePath()
    {
        var j = await Json(await Client.GetAsync("/api/routes"));

        Assert.Equal(TestEnvironment.RouteCount, j.GetArrayLength());
        foreach (var route in j.EnumerateArray())
        {
            Assert.True(route.TryGetProperty("path", out var path));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, path.ValueKind);
        }
    }

    [Fact]
    public async Task EveryRouteDetail_HasAPath()
    {
        for (var id = 1; id <= TestEnvironment.RouteCount; id++)
        {
            var j = await Json(await Client.GetAsync($"/api/routes/{id}"));
            Assert.True(j.GetProperty("path").GetProperty("coordinates").GetArrayLength() >= 2, $"route {id}");
        }
    }

    [Fact]
    public async Task Routes_WithoutLicensedImage_HaveNullAttribution()
    {
        // The legacy wedding palace (no Wikidata item, Unsplash photo) is the last stop of Vilnius/architecture.
        var j = await Json(await Client.GetAsync("/api/routes/2"));
        var places = j.GetProperty("places").EnumerateArray().ToList();
        Assert.Equal(6, places.Count);
        var palace = places[^1];
        Assert.Equal("Дворец бракосочетаний", palace.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, palace.GetProperty("imageAttribution").ValueKind);
        Assert.Equal(JsonValueKind.Null, palace.GetProperty("wikidataId").ValueKind);
    }

    [Fact]
    public async Task RouteById_ReturnsDetail()
    {
        var r = await Client.GetAsync("/api/routes/1");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.Equal(1, j.GetProperty("id").GetInt32());
        Assert.Equal(1, j.GetProperty("themeId").GetInt32());
        Assert.Equal(1, j.GetProperty("cityId").GetInt32());
        Assert.Equal("Vilnius", j.GetProperty("cityName").GetString());
        Assert.Equal("history", j.GetProperty("themeSlug").GetString());
        Assert.Equal(6, j.GetProperty("places").GetArrayLength());
    }

    [Fact]
    public async Task RouteById_Unknown_Returns404Problem()
        => await AssertProblem(await Client.GetAsync("/api/routes/99999"), 404);

    [Theory]
    [InlineData("/api/routes/0")]
    [InlineData("/api/routes/-1")]
    public async Task RouteById_NonPositive_Returns400(string url)
        => await AssertProblem(await Client.GetAsync(url), 400, hasErrors: true);

    [Fact]
    public async Task RouteById_NonNumeric_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/routes/abc")).StatusCode);

    [Fact] public async Task Filter_City() => Assert.Equal(new[] { 1, 2, 3 }, await RouteIds("?cityId=1"));
    [Fact] public async Task Filter_UnknownCity() => Assert.Empty(await RouteIds("?cityId=99999"));
    [Fact]
    public async Task Filter_Theme()
    {
        // Route ids follow the import order of the catalog; theme 2 is architecture.
        var expected = Env.Catalog.Cities.SelectMany(c => c.Routes)
            .Select((route, index) => (route.Theme, Id: index + 1))
            .Where(r => r.Theme == "architecture").Select(r => r.Id).ToArray();
        Assert.Equal(new[] { 2, 5, 8, 11, 14, 17, 20, 23, 26, 29 }, expected.Take(10));
        Assert.Equal(expected, await RouteIds("?themeId=2"));
    }

    // Cross-city isolation: every city returns exactly its own three routes and nothing else.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 4)]
    [InlineData(3, 7)]
    [InlineData(4, 10)]
    [InlineData(5, 13)]
    [InlineData(6, 16)]
    [InlineData(7, 19)]
    [InlineData(8, 22)]
    [InlineData(9, 25)]
    [InlineData(10, 28)]
    public async Task Filter_City_ReturnsOnlyThatCity(int cityId, int firstRouteId)
    {
        var j = await Json(await Client.GetAsync($"/api/routes?cityId={cityId}"));
        Assert.Equal(new[] { firstRouteId, firstRouteId + 1, firstRouteId + 2 }, Ids(j));
        foreach (var route in j.EnumerateArray())
        {
            Assert.Equal(cityId, route.GetProperty("cityId").GetInt32());
            Assert.All(route.GetProperty("places").EnumerateArray(), p => Assert.True(p.GetProperty("id").GetInt32() > 0));
        }
    }

    [Fact]
    public async Task Filter_City_PlacesNeverLeakIntoAnotherCity()
    {
        var all = await Json(await Client.GetAsync("/api/routes"));
        var placeCity = new Dictionary<int, int>();
        foreach (var route in all.EnumerateArray())
        {
            var city = route.GetProperty("cityId").GetInt32();
            foreach (var place in route.GetProperty("places").EnumerateArray())
                Assert.Equal(city, placeCity.TryAdd(place.GetProperty("id").GetInt32(), city)
                    ? city : placeCity[place.GetProperty("id").GetInt32()]);
        }
        Assert.Equal(Env.PlaceCount, placeCity.Count);
    }

    [Fact]
    public async Task Filter_ThemeAndCity_ReturnsExactlyOneRoute()
    {
        var j = await Json(await Client.GetAsync("/api/routes?cityId=6&themeId=3"));
        Assert.Equal(new[] { 18 }, Ids(j));
        Assert.Equal("Vienna", j[0].GetProperty("cityName").GetString());
    }
    [Fact] public async Task Filter_Combined() => Assert.Equal(new[] { 3 }, await RouteIds("?cityId=1&themeId=3"));
    [Fact] public async Task Filter_CombinedMismatch() => Assert.Empty(await RouteIds("?cityId=99999&themeId=3"));

    [Fact] public async Task Search_Cathedral() => Assert.Equal(new[] { 1 }, await RouteIds("?cityId=1&search=" + Uri.EscapeDataString("собор")));
    [Fact] public async Task Search_CaseInsensitive() => Assert.Equal(new[] { 1 }, await RouteIds("?cityId=1&search=" + Uri.EscapeDataString("СОБОР")));
    [Fact] public async Task Search_Synagogue() => Assert.Equal(new[] { 3 }, await RouteIds("?cityId=1&search=" + Uri.EscapeDataString("синагога")));
    [Fact]
    public async Task Search_AcrossCities_FindsRoutesOfSeveralCities()
    {
        var ids = await RouteIds("?search=" + Uri.EscapeDataString("синагога"));
        var j = await Json(await Client.GetAsync("/api/routes?search=" + Uri.EscapeDataString("синагога")));
        Assert.True(j.EnumerateArray().Select(r => r.GetProperty("cityId").GetInt32()).Distinct().Count() >= 5);
        Assert.Contains(3, ids);
    }
    [Fact] public async Task Search_PercentIsLiteral() => Assert.Empty(await RouteIds("?search=%25"));
    [Fact] public async Task Search_UnderscoreIsLiteral() => Assert.Empty(await RouteIds("?search=_"));
    [Fact] public async Task Search_ExclamationIsLiteral() => Assert.Empty(await RouteIds("?search=!"));
    [Fact] public async Task Search_NoMatch() => Assert.Empty(await RouteIds("?search=xyz123"));
    [Fact] public async Task Search_WhitespaceOnly_IgnoredReturnsAll() => Assert.Equal(Enumerable.Range(1, TestEnvironment.RouteCount).ToArray(), await RouteIds("?search=%20%20"));
    [Fact] public async Task Search_CombinedWithCityAndTheme() => Assert.Empty(await RouteIds("?cityId=1&themeId=2&search=" + Uri.EscapeDataString("собор")));

    [Fact] public async Task Sort_Id() => Assert.Equal(Enumerable.Range(1, TestEnvironment.RouteCount).ToArray(), await RouteIds("?sort=id"));

    // Vilnius titles are Russian: Архитектура / Еврейское / Исторический.
    // Order was verified with the postgres:17-alpine container's default collation
    // and matches the documented expectation (2,3,1 and 1,3,2).
    [Fact] public async Task Sort_Title() => Assert.Equal(new[] { 2, 3, 1 }, await RouteIds("?cityId=1&sort=title"));
    [Fact] public async Task Sort_TitleDesc() => Assert.Equal(new[] { 1, 3, 2 }, await RouteIds("?cityId=1&sort=title-desc"));
    [Fact]
    public async Task Sort_TitleDesc_IsTheReverseOfTitle_ForAllCities()
    {
        var asc = await RouteIds("?sort=title");
        var desc = await RouteIds("?sort=title-desc");
        Assert.Equal(TestEnvironment.RouteCount, asc.Length);
        Assert.Equal(asc.Order().ToArray(), desc.Order().ToArray());
        Assert.NotEqual(asc, desc);
    }

    [Theory]
    [InlineData("?cityId=0")]
    [InlineData("?cityId=-1")]
    [InlineData("?themeId=0")]
    [InlineData("?cityId=abc")]
    [InlineData("?sort=bogus")]
    [InlineData("?sort=ID")]
    public async Task InvalidQuery_Returns400(string query)
        => await AssertProblem(await Client.GetAsync("/api/routes" + query), 400, hasErrors: true);

    [Fact]
    public async Task Search_TooLong_Returns400()
        => await AssertProblem(await Client.GetAsync("/api/routes?search=" + new string('a', 201)), 400, hasErrors: true);

    [Fact]
    public async Task Search_NulCharacter_Returns400()
        => await AssertProblem(await Client.GetAsync("/api/routes?search=a%00b"), 400, hasErrors: true);
}

[Collection(DatabaseCollection.Name)]
public class PlacesTests(TestEnvironment env) : ApiTestBase(env)
{
    [Fact]
    public async Task Places_ReturnsAllPlaces()
    {
        var j = await Json(await Client.GetAsync("/api/places"));
        Assert.Equal(Enumerable.Range(1, Env.PlaceCount).ToArray(), Ids(j));
    }

    [Fact]
    public async Task Places_FilterByCity_ReturnsOnlyThatCity()
    {
        var j = await Json(await Client.GetAsync("/api/places?cityId=2"));
        Assert.Equal(13, j.GetArrayLength());   // Warsaw: 5 + 4 + 4 places
        Assert.All(j.EnumerateArray(), p => Assert.Equal("Warsaw", p.GetProperty("cityName").GetString()));
        Assert.All(j.EnumerateArray(), p => Assert.Equal(2, p.GetProperty("cityId").GetInt32()));

        var vilnius = await Json(await Client.GetAsync("/api/places?cityId=1"));
        Assert.Equal(16, vilnius.GetArrayLength());  // 15 catalog places + the legacy wedding palace
        Assert.Empty(Ids(j).Intersect(Ids(vilnius)));
    }

    [Fact]
    public async Task Places_CarryTheRealDataCheckedDate_AndNullWhereItIsUnknown()
    {
        var expected = CatalogImporter.DataCheckedAt(Env.Catalog);
        var vilnius = await Json(await Client.GetAsync("/api/places?cityId=1"));
        var dates = vilnius.EnumerateArray().Select(p => p.GetProperty("dataCheckedAt")).ToList();

        // 15 catalog places were fetched at the catalog's time; the legacy wedding palace has no known date.
        Assert.Equal(15, dates.Count(d => d.ValueKind == JsonValueKind.String && d.GetDateTimeOffset() == expected));
        Assert.Equal(1, dates.Count(d => d.ValueKind == JsonValueKind.Null));

        var route = await Json(await Client.GetAsync("/api/routes/1"));
        Assert.All(route.GetProperty("places").EnumerateArray(),
            p => Assert.Equal(expected, p.GetProperty("dataCheckedAt").GetDateTimeOffset()));
    }

    [Fact]
    public async Task Places_FilterByUnknownCity_ReturnsEmpty()
        => Assert.Equal(0, (await Json(await Client.GetAsync("/api/places?cityId=99999"))).GetArrayLength());

    [Theory]
    [InlineData("?cityId=0")]
    [InlineData("?cityId=-5")]
    [InlineData("?cityId=abc")]
    public async Task Places_InvalidCityId_Returns400(string query)
        => await AssertProblem(await Client.GetAsync("/api/places" + query), 400, hasErrors: true);

    [Fact]
    public async Task Places_AreInTheirCitiesBoundingBox()
    {
        var j = await Json(await Client.GetAsync("/api/places?cityId=10"));   // Paris
        Assert.All(j.EnumerateArray(), p =>
        {
            Assert.InRange(p.GetProperty("latitude").GetDecimal(), 48.7m, 49.0m);
            Assert.InRange(p.GetProperty("longitude").GetDecimal(), 2.2m, 2.5m);
        });
    }

    [Fact]
    public async Task PlaceById_ReturnsPlace()
    {
        var r = await Client.GetAsync("/api/places/1");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.Equal(1, j.GetProperty("id").GetInt32());
        Assert.Equal(1, j.GetProperty("cityId").GetInt32());
        Assert.Equal("Vilnius", j.GetProperty("cityName").GetString());
        Assert.False(string.IsNullOrEmpty(j.GetProperty("name").GetString()));
        Assert.False(string.IsNullOrEmpty(j.GetProperty("address").GetString()));
        // Enriched fields of an adopted legacy row (Vilnius Cathedral).
        Assert.Equal("Q1281237", j.GetProperty("wikidataId").GetString());
        Assert.InRange(j.GetProperty("latitude").GetDecimal(), 54.6m, 54.8m);
        Assert.StartsWith("https://", j.GetProperty("sourceUrl").GetString());
        var attribution = j.GetProperty("imageAttribution");
        Assert.False(string.IsNullOrEmpty(attribution.GetProperty("author").GetString()));
        Assert.False(string.IsNullOrEmpty(attribution.GetProperty("license").GetString()));
        Assert.StartsWith("https://commons.wikimedia.org/", attribution.GetProperty("sourceUrl").GetString());
    }

    [Fact]
    public async Task PlaceById_Unknown_Returns404Problem()
        => await AssertProblem(await Client.GetAsync("/api/places/99999"), 404);

    [Fact]
    public async Task PlaceById_Zero_Returns400()
        => await AssertProblem(await Client.GetAsync("/api/places/0"), 400, hasErrors: true);

    [Fact]
    public async Task PlaceById_NonNumeric_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/places/abc")).StatusCode);
}

[Collection(DatabaseCollection.Name)]
public class RecommendationsTests(TestEnvironment env) : ApiTestBase(env)
{
    private const string Url = "/api/routes/recommendations";

    private Task<HttpResponseMessage> Post(string json) => Client.PostAsync(Url, JsonBody(json));

    [Fact]
    public async Task Recommend_RanksByPreference()
    {
        var r = await Post("""{"cityId":1,"preferredThemeIds":[2,1]}""");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.Equal(2, j.GetArrayLength());
        Assert.Equal(new[] { 2, 1 }, j.EnumerateArray().Select(e => e.GetProperty("route").GetProperty("id").GetInt32()).ToArray());
        Assert.Equal(new[] { 1, 2 }, j.EnumerateArray().Select(e => e.GetProperty("preferenceRank").GetInt32()).ToArray());
    }

    [Fact]
    public async Task Recommend_LimitApplied()
    {
        var j = await Json(await Post("""{"cityId":1,"preferredThemeIds":[3,2,1],"limit":1}"""));
        Assert.Equal(1, j.GetArrayLength());
        Assert.Equal(3, j[0].GetProperty("route").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Recommend_IsIsolatedToTheRequestedCity()
    {
        var j = await Json(await Post("""{"cityId":5,"preferredThemeIds":[3,1]}"""));   // Berlin
        Assert.Equal(new[] { 15, 13 }, j.EnumerateArray().Select(e => e.GetProperty("route").GetProperty("id").GetInt32()).ToArray());
        Assert.All(j.EnumerateArray(), e => Assert.Equal("Berlin", e.GetProperty("route").GetProperty("cityName").GetString()));
    }

    [Fact]
    public async Task Recommend_UnknownCity_ReturnsEmpty()
    {
        var r = await Post("""{"cityId":99999,"preferredThemeIds":[1]}""");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, (await Json(r)).GetArrayLength());
    }

    [Fact]
    public async Task Recommend_UnknownThemeOnly_ReturnsEmpty()
    {
        var j = await Json(await Post("""{"cityId":1,"preferredThemeIds":[99]}"""));
        Assert.Equal(0, j.GetArrayLength());
    }

    [Theory]
    [InlineData("""{"cityId":1,"preferredThemeIds":[]}""")]
    [InlineData("""{"cityId":1}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[1,1]}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[0,2]}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[-1]}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[1],"limit":0}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[1],"limit":21}""")]
    [InlineData("""{"cityId":1,"preferredThemeIds":[1,2,3,4,5,6,7,8,9,10,11]}""")]
    [InlineData("""{"cityId":0,"preferredThemeIds":[1]}""")]
    public async Task Recommend_InvalidModel_Returns400(string json)
        => await AssertProblem(await Post(json), 400, hasErrors: true);

    [Theory]
    [InlineData("""{"cityId":1,"preferredThemeIds":[1""")]
    [InlineData("""{"cityId":"x","preferredThemeIds":[1]}""")]
    [InlineData("not json")]
    public async Task Recommend_MalformedJson_Returns400(string json)
        => await AssertProblem(await Post(json), 400);

    [Fact]
    public async Task Recommend_TextPlain_Returns415()
    {
        var r = await Client.PostAsync(Url, new StringContent("""{"cityId":1,"preferredThemeIds":[1]}""", Encoding.UTF8, "text/plain"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, r.StatusCode);
    }

    // TestServer ignores Kestrel limits, so this runs against a real Kestrel instance.
    [Fact]
    public async Task Recommend_BodyOver16Kb_Returns413()
    {
        using var kestrel = Env.Kestrel.CreateClient();
        var padding = new string(' ', 17 * 1024);
        var r = await kestrel.PostAsync(Url, JsonBody("{\"cityId\":1,\"preferredThemeIds\":[1]" + padding + "}"));
        await AssertProblem(r, 413);
    }

    [Fact]
    public async Task Recommend_BodyUnder16Kb_IsAcceptedByKestrel()
    {
        using var kestrel = Env.Kestrel.CreateClient();
        var padding = new string(' ', 15 * 1024);
        var r = await kestrel.PostAsync(Url, JsonBody("{\"cityId\":1,\"preferredThemeIds\":[1]" + padding + "}"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Recommendations_Get_Returns405()
        => Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Client.GetAsync(Url)).StatusCode);
}

[Collection(DatabaseCollection.Name)]
public class HttpBehaviourTests(TestEnvironment env) : ApiTestBase(env)
{
    [Fact]
    public async Task UnknownPath_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/nothing")).StatusCode);

    [Fact]
    public async Task Put_Returns405()
        => Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Client.PutAsync("/api/cities", JsonBody("{}"))).StatusCode);

    [Fact]
    public async Task ErrorBody_HasMessageTraceIdAndCorrelationId()
    {
        var r = await Client.GetAsync("/api/routes/99999");
        var j = await AssertProblem(r, 404);
        Assert.False(string.IsNullOrEmpty(j.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrEmpty(j.GetProperty("correlationId").GetString()));
    }

    [Fact]
    public async Task CorrelationId_ValidIsEchoed()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/routes/99999");
        req.Headers.Add("X-Correlation-ID", "test_Id-123");
        var r = await Client.SendAsync(req);
        Assert.Equal("test_Id-123", r.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Equal("test_Id-123", (await Json(r)).GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("bad id!")]
    [InlineData("a.b")]
    public async Task CorrelationId_InvalidIsReplaced(string value)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/cities");
        req.Headers.TryAddWithoutValidation("X-Correlation-ID", value);
        var r = await Client.SendAsync(req);
        Assert.Matches("^[0-9a-f]{32}$", r.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task CorrelationId_TooLongIsReplaced()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/cities");
        req.Headers.Add("X-Correlation-ID", new string('a', 65));
        var r = await Client.SendAsync(req);
        Assert.Matches("^[0-9a-f]{32}$", r.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task CorrelationId_MissingIsGenerated()
    {
        var r = await Client.GetAsync("/api/cities");
        Assert.Matches("^[0-9a-f]{32}$", r.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Theory]
    [InlineData("/api/cities")]
    [InlineData("/api/routes/99999")]
    public async Task SecurityHeaders_PresentOnSuccessAndError(string url)
    {
        var r = await Client.GetAsync(url);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Health_Live_Returns200()
    {
        var r = await Client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("Healthy", (await Json(r)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Health_Ready_Returns200WhenDatabaseUp()
    {
        var r = await Client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("Healthy", (await Json(r)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cors_AllowedOrigin_GetsHeader()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/cities");
        req.Headers.Add("Origin", TestEnvironment.AllowedOrigin);
        var r = await Client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(TestEnvironment.AllowedOrigin, r.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Cors_UntrustedOrigin_GetsNoHeader()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/cities");
        req.Headers.Add("Origin", "http://evil.example");
        var r = await Client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False(r.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_Preflight_FromAllowedOrigin()
    {
        var req = new HttpRequestMessage(HttpMethod.Options, "/api/routes/recommendations");
        req.Headers.Add("Origin", TestEnvironment.AllowedOrigin);
        req.Headers.Add("Access-Control-Request-Method", "POST");
        req.Headers.Add("Access-Control-Request-Headers", "content-type");
        var r = await Client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(TestEnvironment.AllowedOrigin, r.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("POST", string.Join(",", r.Headers.GetValues("Access-Control-Allow-Methods")));
    }

    [Fact]
    public async Task OpenApiAndScalar_NotAvailableOutsideDevelopment()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/scalar/v1")).StatusCode);
    }
}

[Collection(DatabaseCollection.Name)]
public class DevelopmentEnvironmentTests(TestEnvironment env)
{
    private readonly HttpClient _client = env.Development.CreateClient();

    [Fact]
    public async Task OpenApiDocument_Available()
    {
        var r = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var doc = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(doc.GetProperty("paths").TryGetProperty("/api/cities", out _));
    }

    [Fact]
    public async Task Scalar_Available()
        => Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/scalar/v1")).StatusCode);

    [Fact]
    public async Task ConnectionStringOverride_WinsOverUserSecrets()
    {
        // Data comes from the container (imported catalog) -> override was used.
        var j = await _client.GetFromJsonAsync<JsonElement>("/api/routes");
        Assert.Equal(TestEnvironment.RouteCount, j.GetArrayLength());
    }
}

[Collection(DatabaseCollection.Name)]
public class DatabaseUnavailableTests(TestEnvironment env)
{
    private readonly HttpClient _client = env.Unreachable.CreateClient();

    [Fact]
    public async Task Ready_Returns503()
    {
        var r = await _client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Equal("Unhealthy", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Live_StillReturns200()
        => Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live")).StatusCode);

    [Fact]
    public async Task UnhandledException_Returns500ProblemWithoutLeakingDetails()
    {
        var r = await _client.GetAsync("/api/cities");
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.StartsWith("application/problem+json", r.Content.Headers.ContentType?.ToString());
        var text = await r.Content.ReadAsStringAsync();
        var j = JsonDocument.Parse(text).RootElement;
        Assert.Equal("An unexpected error occurred.", j.GetProperty("message").GetString());
        Assert.False(string.IsNullOrEmpty(j.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrEmpty(j.GetProperty("correlationId").GetString()));
        Assert.DoesNotContain("Npgsql", text);
        Assert.DoesNotContain("   at ", text);
        Assert.DoesNotContain("127.0.0.1", text);
    }
}

[Collection(DatabaseCollection.Name)]
public class DatabaseRoleTests(TestEnvironment env)
{
    [Fact]
    public async Task AppRole_CanSelect()
    {
        await using var c = new NpgsqlConnection(env.AppConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM routes", c);
        Assert.Equal((long)TestEnvironment.RouteCount, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [Theory]
    [InlineData("INSERT INTO cities (name, country_code) VALUES ('Kaunas', 'LT')")]
    [InlineData("UPDATE cities SET name = 'X'")]
    [InlineData("DELETE FROM places")]
    public async Task AppRole_CannotWrite(string sql)
    {
        await using var c = new NpgsqlConnection(env.AppConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal("42501", ex.SqlState);
    }
}
