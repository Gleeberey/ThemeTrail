using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Observability;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Routing;

public class OsrmPlanningClientTests
{
    private const string Table = """
        {"code":"Ok","durations":[[0,596.1,null],[596.1,0,1300.9],[741.2,1300.9,0]],
         "distances":[[0,798.5,null],[798.5,0,1679.4],[926.7,1679.4,0]]}
        """;

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (OsrmPlanningClient Client, Handler Handler, TestLogger<OsrmPlanningClient> Logger) Create(
        HttpStatusCode status, string body)
    {
        var handler = new Handler(status, body);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://routing.example/"), Timeout = TimeSpan.FromSeconds(5) };
        var gate = new RoutingRequestGate(Options.Create(new RoutingOptions { MinRequestInterval = TimeSpan.Zero }), TimeProvider.System);
        var logger = new TestLogger<OsrmPlanningClient>();
        return (new OsrmPlanningClient(http, gate, logger), handler, logger);
    }

    private static readonly RoutingStop[] Points = [new(54.686178, 25.287302), new(54.686791, 25.290817), new(54.68134, 25.279312)];

    [Fact]
    public void BuildTableUri_UsesTheFootTable_LonLatOrder_AndOneSourceRowWhenAsked()
    {
        Assert.Equal(
            "routed-foot/table/v1/foot/25.287302,54.686178;25.290817,54.686791;25.279312,54.68134?annotations=duration,distance",
            OsrmPlanningClient.BuildTableUri(Points, firstRowOnly: false));
        Assert.EndsWith("?annotations=duration,distance&sources=0", OsrmPlanningClient.BuildTableUri(Points, firstRowOnly: true));
    }

    [Fact]
    public void ParseTable_ReadsDurationsAndDistances_NullMeansUnreachable()
    {
        var matrix = OsrmPlanningClient.ParseTable(JsonDocument.Parse(Table).RootElement, 3, 3);

        Assert.Equal(596.1, matrix.Seconds[0][1]);
        Assert.Null(matrix.Seconds[0][2]);
        Assert.Equal(1679.4, matrix.Meters[1][2]);
    }

    [Theory]
    [InlineData("""{"code":"InvalidQuery"}""")]
    [InlineData("""{"code":"Ok","durations":[[0,1]],"distances":[[0,1]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,-1],[1,0]],"distances":[[0,1],[1,0]]}""")]
    [InlineData("""{"code":"Ok","distances":[[0,1],[1,0]]}""")]
    public void ParseTable_UnusablePayload_IsReportedAsUnavailable(string json)
    {
        Assert.Throws<RoutingUnavailableException>(() =>
            OsrmPlanningClient.ParseTable(JsonDocument.Parse(json).RootElement, 2, 2));
    }

    [Fact]
    public async Task GetWalkingMatrix_MarksTheRequestForRedaction_AndLogsNoCoordinates()
    {
        var (client, handler, logger) = Create(HttpStatusCode.OK, Table);

        var matrix = await client.GetWalkingMatrixAsync(Points, firstRowOnly: false, CancellationToken.None);

        Assert.Equal(3, matrix.Seconds.Length);
        Assert.True(handler.Last!.Options.TryGetValue(OsrmPlanningClient.RedactUrl, out var redact) && redact);
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains("54.68"));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, """{"message":"slow down"}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>")]
    public async Task GetWalkingMatrix_ProviderError_IsUnavailable_AndTheLogHasNoCoordinates(HttpStatusCode status, string body)
    {
        var (client, _, logger) = Create(status, body);

        await Assert.ThrowsAsync<RoutingUnavailableException>(() =>
            client.GetWalkingMatrixAsync(Points, firstRowOnly: true, CancellationToken.None));
        Assert.NotEmpty(logger.Entries);
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains("54.68") || e.Message.Contains("25.28"));
    }

    [Fact]
    public async Task GetWalkingRoute_NoRoute_IsReportedAsNoRoute()
    {
        var (client, _, _) = Create(HttpStatusCode.BadRequest, """{"code":"NoRoute"}""");

        await Assert.ThrowsAsync<NoRouteFoundException>(() => client.GetWalkingRouteAsync(Points, CancellationToken.None));
    }

    [Fact]
    public async Task GetWalkingRoute_ParsesTheRoute()
    {
        var (client, handler, _) = Create(HttpStatusCode.OK, OsrmSamples.Route(3));

        var route = await client.GetWalkingRouteAsync(Points, CancellationToken.None);

        Assert.Equal(2, route.Legs.Count);
        Assert.StartsWith("/routed-foot/route/v1/foot/", handler.Last!.RequestUri!.AbsolutePath);
    }

    [Fact]
    public void RedactPlanningUrl_RemovesTheCoordinatesFromTheSpan_OnlyForMarkedRequests()
    {
        using var activity = new Activity("test");
        var uri = "https://routing.example/routed-foot/table/v1/foot/25.287302,54.686178;25.29,54.68";
        activity.SetTag("url.full", uri);
        activity.SetTag("url.path", "/routed-foot/table/v1/foot/25.287302,54.686178;25.29,54.68");

        var plain = new HttpRequestMessage(HttpMethod.Get, uri);
        TelemetryExtensions.RedactPlanningUrl(activity, plain);
        Assert.Equal(uri, activity.GetTagItem("url.full"));

        var marked = new HttpRequestMessage(HttpMethod.Get, uri);
        marked.Options.Set(OsrmPlanningClient.RedactUrl, true);
        TelemetryExtensions.RedactPlanningUrl(activity, marked);
        Assert.Equal("https://routing.example/routed-foot/[redacted]", activity.GetTagItem("url.full"));
        Assert.Null(activity.GetTagItem("url.path"));
    }
}
