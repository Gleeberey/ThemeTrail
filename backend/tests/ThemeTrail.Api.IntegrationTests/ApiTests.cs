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
    public async Task Cities_ReturnsVilnius()
    {
        var r = await Client.GetAsync("/api/cities");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("application/json", r.Content.Headers.ContentType?.ToString());
        var j = await Json(r);
        Assert.Equal(1, j.GetArrayLength());
        Assert.Equal(1, j[0].GetProperty("id").GetInt32());
        Assert.Equal("Vilnius", j[0].GetProperty("name").GetString());
        Assert.Equal("LT", j[0].GetProperty("countryCode").GetString());
    }

    [Fact]
    public async Task Themes_ReturnsThreeThemes()
    {
        var j = await Json(await Client.GetAsync("/api/themes"));
        Assert.Equal(new[] { 1, 2, 3 }, Ids(j));
        Assert.Equal(["history", "architecture", "heritage"],
            j.EnumerateArray().Select(e => e.GetProperty("slug").GetString() ?? string.Empty).ToArray());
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
    public async Task Routes_ReturnsThreeRoutesWithOrderedPlaces()
    {
        var j = await Json(await Client.GetAsync("/api/routes"));
        Assert.Equal(new[] { 1, 2, 3 }, Ids(j));
        foreach (var route in j.EnumerateArray())
        {
            var orders = route.GetProperty("places").EnumerateArray()
                .Select(p => p.GetProperty("visitOrder").GetInt32()).ToArray();
            Assert.Equal(new[] { 1, 2, 3, 4 }, orders);
        }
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
        Assert.Equal(4, j.GetProperty("places").GetArrayLength());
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
    [Fact] public async Task Filter_Theme() => Assert.Equal(new[] { 2 }, await RouteIds("?themeId=2"));
    [Fact] public async Task Filter_Combined() => Assert.Equal(new[] { 3 }, await RouteIds("?cityId=1&themeId=3"));
    [Fact] public async Task Filter_CombinedMismatch() => Assert.Empty(await RouteIds("?cityId=99999&themeId=3"));

    [Fact] public async Task Search_Cathedral() => Assert.Equal(new[] { 1 }, await RouteIds("?search=" + Uri.EscapeDataString("собор")));
    [Fact] public async Task Search_CaseInsensitive() => Assert.Equal(new[] { 1 }, await RouteIds("?search=" + Uri.EscapeDataString("СОБОР")));
    [Fact] public async Task Search_Synagogue() => Assert.Equal(new[] { 3 }, await RouteIds("?search=" + Uri.EscapeDataString("синагога")));
    [Fact] public async Task Search_PercentIsLiteral() => Assert.Empty(await RouteIds("?search=%25"));
    [Fact] public async Task Search_UnderscoreIsLiteral() => Assert.Empty(await RouteIds("?search=_"));
    [Fact] public async Task Search_ExclamationIsLiteral() => Assert.Empty(await RouteIds("?search=!"));
    [Fact] public async Task Search_NoMatch() => Assert.Empty(await RouteIds("?search=xyz123"));
    [Fact] public async Task Search_WhitespaceOnly_IgnoredReturnsAll() => Assert.Equal(new[] { 1, 2, 3 }, await RouteIds("?search=%20%20"));
    [Fact] public async Task Search_CombinedWithTheme() => Assert.Empty(await RouteIds("?themeId=2&search=" + Uri.EscapeDataString("собор")));

    [Fact] public async Task Sort_Id() => Assert.Equal(new[] { 1, 2, 3 }, await RouteIds("?sort=id"));

    // Seeded titles are Russian: Архитектура / Еврейское / Исторический.
    // Order was verified with the postgres:17-alpine container's default collation
    // and matches the documented expectation (2,3,1 and 1,3,2).
    [Fact] public async Task Sort_Title() => Assert.Equal(new[] { 2, 3, 1 }, await RouteIds("?sort=title"));
    [Fact] public async Task Sort_TitleDesc() => Assert.Equal(new[] { 1, 3, 2 }, await RouteIds("?sort=title-desc"));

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
    public async Task Places_ReturnsTwelve()
    {
        var j = await Json(await Client.GetAsync("/api/places"));
        Assert.Equal(Enumerable.Range(1, 12).ToArray(), Ids(j));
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
        // Data comes from the container (3 seeded routes) -> override was used.
        var j = await _client.GetFromJsonAsync<JsonElement>("/api/routes");
        Assert.Equal(3, j.GetArrayLength());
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
        Assert.Equal(3L, (long)(await cmd.ExecuteScalarAsync())!);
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
