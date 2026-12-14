using System.Net;
using System.Text.Json;
using Npgsql;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>Catalogue content in the interface languages (migration 006): translations, fallbacks and validation.</summary>
[Collection(DatabaseCollection.Name)]
public class LocalizationTests(TestEnvironment env) : ApiTestBase(env)
{
    private const string GediminasTower = "Q1497616";
    private const string VilniusCathedral = "Q1281237";
    private const string Vilnius = "Q216";

    private async Task SeedAsync()
    {
        await using var c = new NpgsqlConnection(Env.AdminConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO theme_translations (theme_id, locale, name, description, source)
            SELECT id, 'en', 'History', 'The historic city centre.', 'ai-assisted' FROM themes WHERE slug = 'history'
            ON CONFLICT DO NOTHING;

            INSERT INTO city_translations (city_id, locale, name, name_source, description, description_source)
            SELECT id, 'en', 'Vilnius', 'wikidata', 'Capital of Lithuania.', 'ai-assisted' FROM cities WHERE wikidata_id = @vilnius
            ON CONFLICT DO NOTHING;
            INSERT INTO city_translations (city_id, locale, name, name_source)
            SELECT id, 'lt', 'Vilnius', 'wikidata' FROM cities WHERE wikidata_id = @vilnius
            ON CONFLICT DO NOTHING;

            INSERT INTO route_translations (route_id, locale, title, subtitle, description, source)
            SELECT r.id, 'en', 'Historic Vilnius (translated)', NULL, 'A walk through the Old Town.', 'ai-assisted'
            FROM routes r JOIN cities c ON c.id = r.city_id WHERE c.wikidata_id = @vilnius AND r.slug = 'history'
            ON CONFLICT DO NOTHING;

            INSERT INTO place_translations (place_id, locale, name, name_source, description, description_source)
            SELECT id, 'en', 'Gediminas Tower', 'wikidata', 'The only surviving tower of the Upper Castle.', 'ai-assisted'
            FROM places WHERE wikidata_id = @tower
            ON CONFLICT DO NOTHING;
            INSERT INTO place_translations (place_id, locale, name, name_source)
            SELECT id, 'en', 'Vilnius Cathedral', 'wikidata' FROM places WHERE wikidata_id = @cathedral
            ON CONFLICT DO NOTHING;
            INSERT INTO place_translations (place_id, locale, name, name_source)
            SELECT id, 'lt', 'Vilniaus arkikatedra', 'wikidata' FROM places WHERE wikidata_id = @cathedral
            ON CONFLICT DO NOTHING;
            """, c);
        cmd.Parameters.AddWithValue("vilnius", Vilnius);
        cmd.Parameters.AddWithValue("tower", GediminasTower);
        cmd.Parameters.AddWithValue("cathedral", VilniusCathedral);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<int> VilniusHistoryRouteIdAsync()
    {
        await using var c = new NpgsqlConnection(Env.AdminConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT r.id FROM routes r JOIN cities c ON c.id = r.city_id WHERE c.wikidata_id = @q AND r.slug = 'history'", c);
        cmd.Parameters.AddWithValue("q", Vilnius);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    private static JsonElement Place(JsonElement route, string qid)
        => route.GetProperty("places").EnumerateArray().Single(p => p.GetProperty("wikidataId").GetString() == qid);

    [Fact]
    public async Task Themes_InEnglish_UseTheTranslation_AndFallBackToRussian()
    {
        await SeedAsync();
        var themes = await Json(await Client.GetAsync("/api/themes?lang=en"));

        var history = themes.EnumerateArray().Single(t => t.GetProperty("slug").GetString() == "history");
        Assert.Equal("History", history.GetProperty("name").GetString());
        Assert.Equal("The historic city centre.", history.GetProperty("description").GetString());
        Assert.Equal("en", history.GetProperty("contentLocale").GetString());

        var heritage = themes.EnumerateArray().Single(t => t.GetProperty("slug").GetString() == "heritage");
        Assert.Equal("Наследие и память", heritage.GetProperty("name").GetString());
        Assert.Equal("ru", heritage.GetProperty("contentLocale").GetString());
    }

    [Fact]
    public async Task Themes_WithoutLanguage_StayRussian()
    {
        await SeedAsync();
        var history = await Json(await Client.GetAsync("/api/themes/history"));
        Assert.Equal("История", history.GetProperty("name").GetString());
        Assert.Equal("ru", history.GetProperty("contentLocale").GetString());
    }

    [Theory]
    [InlineData("lang=xx")]
    [InlineData("lang=english")]
    [InlineData("lang=en&lang=de")]
    public async Task UnsupportedLanguage_Returns400WithLangError(string query)
    {
        var r = await Client.GetAsync($"/api/routes?{query}");
        var body = await AssertProblem(r, 400, hasErrors: true);
        Assert.True(body.GetProperty("errors").TryGetProperty("lang", out _));
    }

    [Fact]
    public async Task LanguageCode_IsCaseInsensitive()
    {
        await SeedAsync();
        var themes = await Json(await Client.GetAsync("/api/themes?lang=EN"));
        Assert.Contains(themes.EnumerateArray(), t => t.GetProperty("name").GetString() == "History");
    }

    [Fact]
    public async Task Route_InEnglish_TranslatesTitle_AndMarksUntranslatedPlaceDescriptions()
    {
        await SeedAsync();
        var id = await VilniusHistoryRouteIdAsync();
        var route = await Json(await Client.GetAsync($"/api/routes/{id}?lang=en"));

        Assert.Equal("Historic Vilnius (translated)", route.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, route.GetProperty("subtitle").ValueKind);
        Assert.Equal("en", route.GetProperty("contentLocale").GetString());

        var tower = Place(route, GediminasTower);
        Assert.Equal("Gediminas Tower", tower.GetProperty("name").GetString());
        Assert.Equal("en", tower.GetProperty("contentLocale").GetString());

        // Name translated (Wikidata label), description not: the Russian text is served and marked as such.
        var cathedral = Place(route, VilniusCathedral);
        Assert.Equal("Vilnius Cathedral", cathedral.GetProperty("name").GetString());
        Assert.Equal("ru", cathedral.GetProperty("contentLocale").GetString());
        Assert.Matches("[А-Яа-я]", cathedral.GetProperty("description").GetString());
    }

    [Fact]
    public async Task PlaceNames_FallBackToEnglish_ThenToRussian()
    {
        await SeedAsync();
        var id = await VilniusHistoryRouteIdAsync();
        var route = await Json(await Client.GetAsync($"/api/routes/{id}?lang=lt"));

        Assert.Equal("Vilniaus arkikatedra", Place(route, VilniusCathedral).GetProperty("name").GetString());
        Assert.Equal("Gediminas Tower", Place(route, GediminasTower).GetProperty("name").GetString());
        // The route has no Lithuanian translation.
        Assert.Equal("ru", route.GetProperty("contentLocale").GetString());

        var russian = await Json(await Client.GetAsync($"/api/routes/{id}"));
        Assert.Equal("Башня Гедимина", Place(russian, GediminasTower).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Cities_HaveLocalizedDisplayNames()
    {
        await SeedAsync();
        var english = await Json(await Client.GetAsync("/api/cities?lang=en"));
        var vilnius = english.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Vilnius");
        Assert.Equal("Vilnius", vilnius.GetProperty("displayName").GetString());
        Assert.Equal("Capital of Lithuania.", vilnius.GetProperty("description").GetString());
        Assert.Equal("en", vilnius.GetProperty("contentLocale").GetString());

        var lithuanian = await Json(await Client.GetAsync("/api/cities?lang=lt"));
        var vilniusLt = lithuanian.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Vilnius");
        Assert.Equal("ru", vilniusLt.GetProperty("contentLocale").GetString());

        var russian = await Json(await Client.GetAsync("/api/cities"));
        var vilniusRu = russian.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Vilnius");
        Assert.Equal(vilniusRu.GetProperty("nameRu").GetString(), vilniusRu.GetProperty("displayName").GetString());

        // A city without any translation keeps its base name outside Russian.
        var paris = english.EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Paris");
        Assert.Equal("Paris", paris.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Search_FindsTranslatedTitlesAndPlaceNames_InTheRequestedLanguage()
    {
        await SeedAsync();
        var id = await VilniusHistoryRouteIdAsync();

        Assert.Contains(id, Ids(await Json(await Client.GetAsync("/api/routes?search=translated&lang=en"))));
        Assert.Contains(id, Ids(await Json(await Client.GetAsync("/api/routes?search=Gediminas%20Tower&lang=en"))));
        Assert.DoesNotContain(id, Ids(await Json(await Client.GetAsync("/api/routes?search=translated"))));
    }

    [Fact]
    public async Task SortByTitle_UsesTheTitleShownInTheRequestedLanguage()
    {
        await SeedAsync();
        var routes = await Json(await Client.GetAsync("/api/routes?cityId=1&sort=title&lang=en"));
        var titles = routes.EnumerateArray().Select(r => r.GetProperty("title").GetString() ?? "").ToList();
        Assert.Contains("Historic Vilnius (translated)", titles);
        Assert.Equal(titles.OrderBy(t => t, StringComparer.Create(System.Globalization.CultureInfo.InvariantCulture, false)), titles,
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task Places_InEnglish_UseTranslatedNames()
    {
        await SeedAsync();
        var places = await Json(await Client.GetAsync("/api/places?cityId=1&lang=en"));
        Assert.Contains(places.EnumerateArray(), p => p.GetProperty("name").GetString() == "Gediminas Tower");
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/places/1?lang=en")).StatusCode);
    }

    [Fact]
    public async Task Recommendations_AcceptTheLanguage()
    {
        await SeedAsync();
        var r = await Client.PostAsync("/api/routes/recommendations?lang=en",
            JsonBody("""{"cityId":1,"preferredThemeIds":[1]}"""));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var list = await Json(r);
        Assert.Contains(list.EnumerateArray(), item => item.ToString().Contains("Historic Vilnius (translated)", StringComparison.Ordinal));
    }
}
