using System.Net;
using ThemeTrail.DataImporter.Http;
using ThemeTrail.DataImporter.Wikidata;

namespace ThemeTrail.DataImporter.Tests;

public class WikidataParserTests
{
    private const string Json = """
    {
      "entities": {
        "Q1": {
          "id": "Q1",
          "labels": { "ru": { "language": "ru", "value": "собор" }, "en": { "language": "en", "value": "Cathedral" } },
          "sitelinks": { "ruwiki": { "site": "ruwiki", "title": "Собор (Вильнюс)" } },
          "claims": {
            "P625": [ { "rank": "normal", "mainsnak": { "snaktype": "value", "datavalue": { "value": { "latitude": 54.685556789, "longitude": 25.287777777 } } } } ],
            "P18": [
              { "rank": "normal", "mainsnak": { "snaktype": "value", "datavalue": { "value": "Normal.jpg" } } },
              { "rank": "preferred", "mainsnak": { "snaktype": "value", "datavalue": { "value": "Preferred.jpg" } } },
              { "rank": "deprecated", "mainsnak": { "snaktype": "value", "datavalue": { "value": "Old.jpg" } } },
              { "rank": "normal", "mainsnak": { "snaktype": "somevalue" } }
            ],
            "P6375": [ { "rank": "normal", "mainsnak": { "snaktype": "value", "datavalue": { "value": { "text": "Katedros aikštė 1", "language": "lt" } } } } ],
            "P669": [ { "rank": "normal",
                        "mainsnak": { "snaktype": "value", "datavalue": { "value": { "id": "Q99" } } },
                        "qualifiers": { "P670": [ { "datavalue": { "value": "7" } } ] } } ],
            "P131": [ { "rank": "normal", "mainsnak": { "snaktype": "value", "datavalue": { "value": { "id": "Q55" } } } } ]
          }
        },
        "Q2": { "id": "Q2", "labels": {}, "claims": {} },
        "Q3": { "id": "Q3", "missing": "" }
      }
    }
    """;

    [Fact]
    public void ParseEntities_ReadsLabelsCoordinatesImagesAndAddress()
    {
        var entities = WikidataParser.ParseEntities(Json);
        Assert.Equal(2, entities.Count);

        var e = entities["Q1"];
        Assert.Equal("собор", e.Label("ru"));
        Assert.Equal("Cathedral", e.Label("en"));
        Assert.Null(e.Label("de"));
        Assert.Equal("Собор (Вильнюс)", e.SitelinkTitles["ruwiki"]);
        Assert.Equal(54.685557m, e.Latitude);
        Assert.Equal(25.287778m, e.Longitude);
        Assert.Equal(["Preferred.jpg", "Normal.jpg"], e.ImageFiles);
        Assert.Equal("Preferred.jpg", e.ImageFile);
        Assert.Equal("Katedros aikštė 1", e.StreetAddress);
        Assert.Equal("Q99", e.StreetId);
        Assert.Equal("7", e.HouseNumber);
        Assert.Equal("Q55", e.DistrictId);
    }

    [Fact]
    public void ParseEntities_EntityWithoutClaims_HasNoCoordinatesOrImages()
    {
        var e = WikidataParser.ParseEntities(Json)["Q2"];
        Assert.Null(e.Latitude);
        Assert.Empty(e.ImageFiles);
        Assert.Null(e.ImageFile);
        Assert.Null(e.StreetAddress);
    }

    [Fact]
    public void ParseEntities_ApiError_Throws() =>
        Assert.Throws<InvalidDataException>(() =>
            WikidataParser.ParseEntities("""{ "error": { "code": "x", "info": "bad things" } }"""));

    [Fact]
    public void ParseEntities_NoEntitiesProperty_ReturnsEmpty() =>
        Assert.Empty(WikidataParser.ParseEntities("{}"));
}

public class WikidataClientTests
{
    private static string EntitiesJson(IEnumerable<string> ids) =>
        "{\"entities\":{" + string.Join(",", ids.Select(id => $"\"{id}\":{{\"id\":\"{id}\",\"labels\":{{\"en\":{{\"value\":\"{id}\"}}}}}}")) + "}}";

    [Fact]
    public async Task GetEntities_SplitsIntoBatchesOfFifty()
    {
        var handler = new FakeHandler(request =>
        {
            var ids = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["ids"]!.Split('|');
            Assert.True(ids.Length <= 50);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(EntitiesJson(ids)),
            };
        });
        var client = new WikidataClient(new HttpClient(handler), TimeSpan.Zero);

        var ids = Enumerable.Range(1, 120).Select(i => $"Q{i}").Append("Q1").ToList();
        var result = await client.GetEntitiesAsync(ids, labelsOnly: false, CancellationToken.None);

        Assert.Equal(120, result.Count);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("props=labels%7Cclaims%7Csitelinks", handler.Requests[0].Query);
    }

    [Fact]
    public async Task GetEntities_LabelsOnly_RequestsOnlyLabels()
    {
        var handler = new FakeHandler(FakeHandler.Json(EntitiesJson(["Q5"])));
        var client = new WikidataClient(new HttpClient(handler), TimeSpan.Zero);
        await client.GetEntitiesAsync(["Q5"], labelsOnly: true, CancellationToken.None);
        Assert.Contains("props=labels&", handler.Requests[0].Query);
    }

    [Theory]
    [InlineData("Q0")]
    [InlineData("X12")]
    [InlineData("Q12|Q13")]
    [InlineData("")]
    public async Task GetEntities_InvalidQid_Throws(string id)
    {
        var client = new WikidataClient(new HttpClient(new FakeHandler(FakeHandler.Json("{}"))), TimeSpan.Zero);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.GetEntitiesAsync([id], false, CancellationToken.None));
    }

    [Fact]
    public async Task GetEntities_HttpError_Throws()
    {
        var handler = new FakeHandler(FakeHandler.Json("{}", HttpStatusCode.Forbidden));
        var client = new WikidataClient(new HttpClient(handler), TimeSpan.Zero);
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetEntitiesAsync(["Q1"], false, CancellationToken.None));
    }

    [Theory]
    [InlineData("Q1", true)]
    [InlineData("Q123456", true)]
    [InlineData("q1", false)]
    [InlineData("Q01", false)]
    public void IsValidQid(string id, bool expected) => Assert.Equal(expected, WikidataClient.IsValidQid(id));
}

public class RetryHandlerTests
{
    [Fact]
    public async Task RetriesOn429_HonouringRetryAfter_ThenSucceeds()
    {
        var waits = new List<TimeSpan>();
        var inner = new FakeHandler(
            _ =>
            {
                var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
                return r;
            },
            _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            FakeHandler.Json("{}"));
        var http = new HttpClient(new RetryHandler(inner, 5, (d, _) => { waits.Add(d); return Task.CompletedTask; }));

        var response = await http.GetAsync("https://example.org/x");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, inner.Requests.Count);
        Assert.Equal(TimeSpan.FromSeconds(7), waits[0]);
        Assert.Equal(TimeSpan.FromSeconds(2), waits[1]); // exponential backoff on the second attempt (2^1)
    }

    [Fact]
    public async Task GivesUpAfterMaxRetries_ReturningLastResponse()
    {
        var inner = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var http = new HttpClient(new RetryHandler(inner, 2, (_, _) => Task.CompletedTask));

        var response = await http.GetAsync("https://example.org/x");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(3, inner.Requests.Count);
    }

    [Fact]
    public async Task DoesNotRetryClientErrors()
    {
        var inner = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var http = new HttpClient(new RetryHandler(inner, 5, (_, _) => Task.CompletedTask));

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("https://example.org/x")).StatusCode);
        Assert.Single(inner.Requests);
    }

    [Fact]
    public void ComputeDelay_CapsAtOneMinute_AndSupportsHttpDate()
    {
        var capped = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        Assert.Equal(TimeSpan.FromSeconds(60), RetryHandler.ComputeDelay(10, capped));

        var dated = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        dated.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddSeconds(-30));
        Assert.Equal(TimeSpan.Zero, RetryHandler.ComputeDelay(0, dated));

        var future = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        future.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddSeconds(20));
        Assert.InRange(RetryHandler.ComputeDelay(0, future), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(21));
    }

    [Fact]
    public void UserAgent_FollowsWikimediaPolicy_WithoutPersonalData()
    {
        using var client = ImporterHttpClient.Create();
        var agent = client.DefaultRequestHeaders.UserAgent.ToString();
        Assert.Contains("ThemeTrail-DataImporter/1.0", agent);
        Assert.Contains("https://github.com/Gleeberey/ThemeTrail", agent);
        Assert.DoesNotContain("@", agent);
    }
}
