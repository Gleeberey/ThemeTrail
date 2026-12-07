using ThemeTrail.DataImporter.Commons;

namespace ThemeTrail.DataImporter.Tests;

public class CommonsParserTests
{
    private const string Json = """
    {
      "query": {
        "normalized": [ { "from": "File:Foo_bar.jpg", "to": "File:Foo bar.jpg" } ],
        "redirects": [ { "from": "File:Old name.jpg", "to": "File:New name.jpg" } ],
        "pages": {
          "1": {
            "title": "File:Foo bar.jpg",
            "imageinfo": [ {
              "thumburl": "https://upload.wikimedia.org/thumb/800px-Foo_bar.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo",
              "url": "https://upload.wikimedia.org/Foo_bar.jpg",
              "descriptionurl": "https://commons.wikimedia.org/wiki/File:Foo_bar.jpg",
              "extmetadata": {
                "Artist": { "value": "<a href=\"//commons.wikimedia.org/wiki/User:X\">Jane &amp; John</a>" },
                "LicenseShortName": { "value": "CC BY-SA 4.0" },
                "LicenseUrl": { "value": "https://creativecommons.org/licenses/by-sa/4.0" }
              }
            } ]
          },
          "2": {
            "title": "File:New name.jpg",
            "imageinfo": [ { "url": "https://upload.wikimedia.org/n.jpg", "extmetadata": { "LicenseShortName": { "value": "Public domain" } } } ]
          },
          "-1": { "title": "File:Missing.jpg", "missing": "" },
          "3": { "title": "File:NoInfo.jpg" }
        }
      }
    }
    """;

    [Fact]
    public void ParseImageInfo_ReadsAttributionFields()
    {
        var result = CommonsParser.ParseImageInfo(Json);

        var info = result["Foo bar.jpg"];
        Assert.Equal("Jane & John", info.Author);
        Assert.Equal("CC BY-SA 4.0", info.LicenseShortName);
        Assert.Equal("https://creativecommons.org/licenses/by-sa/4.0", info.LicenseUrl);
        Assert.Equal("https://upload.wikimedia.org/thumb/800px-Foo_bar.jpg", info.ThumbnailUrl);
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Foo_bar.jpg", info.DescriptionUrl);
    }

    [Fact]
    public void ParseImageInfo_ResolvesNormalizedTitlesAndRedirects()
    {
        var result = CommonsParser.ParseImageInfo(Json);
        Assert.Same(result["Foo bar.jpg"], result["Foo bar.jpg"]);
        Assert.Equal("Public domain", result["New name.jpg"].LicenseShortName);
        Assert.Equal("Public domain", result["Old name.jpg"].LicenseShortName);
        Assert.Null(result["New name.jpg"].Author);
    }

    [Fact]
    public void ParseImageInfo_SkipsMissingPagesAndPagesWithoutImageInfo()
    {
        var result = CommonsParser.ParseImageInfo(Json);
        Assert.DoesNotContain("Missing.jpg", result.Keys);
        Assert.DoesNotContain("NoInfo.jpg", result.Keys);
    }

    [Fact]
    public void ParseImageInfo_WithoutQuery_ReturnsEmpty() => Assert.Empty(CommonsParser.ParseImageInfo("{}"));

    [Theory]
    [InlineData("<b>Name</b>  Surname", "Name Surname")]
    [InlineData("A &lt;b&gt; B", "A <b> B")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("<br/>", null)]
    public void StripHtml(string? input, string? expected) => Assert.Equal(expected, CommonsParser.StripHtml(input));

    [Theory]
    [InlineData("File:foo_bar.jpg", "Foo bar.jpg")]
    [InlineData("  file:Foo bar.jpg ", "Foo bar.jpg")]
    [InlineData("foo.jpg", "Foo.jpg")]
    [InlineData("", "")]
    public void NormalizeTitle(string input, string expected) => Assert.Equal(expected, CommonsParser.NormalizeTitle(input));
}

public class CommonsClientTests
{
    [Fact]
    public async Task GetImageInfo_BatchesAndRequestsThumbnailAndMetadata()
    {
        var handler = new FakeHandler(FakeHandler.Json("""{ "query": { "pages": {} } }"""));
        var client = new CommonsClient(new HttpClient(handler), TimeSpan.Zero);

        var files = Enumerable.Range(1, 85).Select(i => $"File {i}.jpg").Append("File:file 1.jpg");
        var result = await client.GetImageInfoAsync(files, CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(3, handler.Requests.Count); // 85 distinct files, 40 per batch
        Assert.Contains("iiurlwidth=800", handler.Requests[0].Query);
        Assert.Contains("extmetadata", handler.Requests[0].Query);
    }
}
