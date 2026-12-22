using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using ThemeTrail.Api.Observability;
using ThemeTrail.Api.Routing;
using ThemeTrail.Api.UnitTests.Support;

namespace ThemeTrail.Api.UnitTests.Routing;

public class OsrmPlanningClientTests
{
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
    public async Task GetWalkingRoute_UsesTheFootProfile_AndParsesTheRoute()
    {
        var (client, handler, _) = Create(HttpStatusCode.OK, OsrmSamples.Route(3));

        var route = await client.GetWalkingRouteAsync(Points, CancellationToken.None);

        Assert.Equal(2, route.Legs.Count);
        Assert.StartsWith("/routed-foot/route/v1/foot/25.287302,54.686178;", handler.Last!.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetWalkingRoute_MarksTheRequestForRedaction_AndLogsNoCoordinates()
    {
        var (client, handler, logger) = Create(HttpStatusCode.OK, OsrmSamples.Route(3));

        await client.GetWalkingRouteAsync(Points, CancellationToken.None);

        Assert.True(handler.Last!.Options.TryGetValue(OsrmPlanningClient.RedactUrl, out var redact) && redact);
        Assert.Empty(logger.Entries);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, """{"message":"slow down"}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>")]
    [InlineData(HttpStatusCode.OK, "<html>proxy page</html>")]
    public async Task GetWalkingRoute_ProviderError_IsUnavailable_AndTheLogHasNoCoordinates(HttpStatusCode status, string body)
    {
        var (client, _, logger) = Create(status, body);

        await Assert.ThrowsAsync<RoutingUnavailableException>(() =>
            client.GetWalkingRouteAsync(Points, CancellationToken.None));
        Assert.NotEmpty(logger.Entries);
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains("54.68") || e.Message.Contains("25.28"));
    }

    [Fact]
    public async Task GetWalkingRoute_UnusableRoute_IsUnavailable()
    {
        var (client, _, _) = Create(HttpStatusCode.OK, OsrmSamples.Route(3, legs: 1));

        await Assert.ThrowsAsync<RoutingUnavailableException>(() =>
            client.GetWalkingRouteAsync(Points, CancellationToken.None));
    }

    [Fact]
    public async Task GetWalkingRoute_NoRoute_IsReportedAsNoRoute()
    {
        var (client, _, _) = Create(HttpStatusCode.BadRequest, """{"code":"NoRoute"}""");

        await Assert.ThrowsAsync<NoRouteFoundException>(() => client.GetWalkingRouteAsync(Points, CancellationToken.None));
    }

    [Fact]
    public async Task GetWalkingRoute_NeedsTwoPoints()
    {
        var (client, _, _) = Create(HttpStatusCode.OK, OsrmSamples.Route(2));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetWalkingRouteAsync([Points[0]], CancellationToken.None));
    }

    [Fact]
    public void RedactPlanningUrl_RemovesTheCoordinatesFromTheSpan_OnlyForMarkedRequests()
    {
        using var activity = new Activity("test");
        var uri = "https://routing.example/routed-foot/route/v1/foot/25.287302,54.686178;25.29,54.68";
        activity.SetTag("url.full", uri);
        activity.SetTag("url.path", "/routed-foot/route/v1/foot/25.287302,54.686178;25.29,54.68");

        using var plain = new HttpRequestMessage(HttpMethod.Get, uri);
        TelemetryExtensions.RedactPlanningUrl(activity, plain);
        Assert.Equal(uri, activity.GetTagItem("url.full"));

        using var marked = new HttpRequestMessage(HttpMethod.Get, uri);
        marked.Options.Set(OsrmPlanningClient.RedactUrl, true);
        TelemetryExtensions.RedactPlanningUrl(activity, marked);
        Assert.Equal("https://routing.example/routed-foot/[redacted]", activity.GetTagItem("url.full"));
        Assert.Null(activity.GetTagItem("url.path"));
    }
}
