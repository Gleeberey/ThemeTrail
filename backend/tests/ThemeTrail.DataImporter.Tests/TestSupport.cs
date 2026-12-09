using System.Net;
using System.Text;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.DataImporter.Tests;

/// <summary>Scripted HttpMessageHandler: returns queued responses and records the requests.</summary>
public sealed class FakeHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] responses) : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new(responses);

    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        var next = _responses.Count > 1 ? _responses.Dequeue() : _responses.Peek();
        return Task.FromResult(next(request));
    }

    public static Func<HttpRequestMessage, HttpResponseMessage> Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        _ => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public static class Samples
{
    public static CatalogImage Image(string license = "CC BY-SA 4.0", string? author = "Jane Doe") =>
        new("File.jpg", "https://upload.wikimedia.org/x.jpg", "https://commons.wikimedia.org/wiki/File:File.jpg",
            author, license, "https://creativecommons.org/licenses/by-sa/4.0");

    public static CatalogPlace Place(
        string qid, decimal? lat = 54.68m, decimal? lon = 25.28m, string name = "Место", CatalogImage? image = null,
        string address = "Street 1, Vilnius") =>
        new(qid, name + qid, "wikidata-label-ru", "Описание", address, "wikidata-P6375", lat, lon,
            "https://ru.wikipedia.org/wiki/X", $"https://www.wikidata.org/wiki/{qid}", image ?? Image(), null);

    /// <summary>A straight polyline through the located places with a plausible walking distance and duration.</summary>
    public static CatalogPath? PathFor(IEnumerable<CatalogPlace> places)
    {
        var points = places.Where(p => p.Latitude is not null && p.Longitude is not null)
            .Select(p => new[] { (double)p.Latitude!.Value, (double)p.Longitude!.Value }).ToList();
        if (points.Count < 2) return null;
        double straight = 0;
        for (var i = 1; i < points.Count; i++)
            straight += ThemeTrail.DataImporter.Fetching.RouteMetrics.HaversineMeters(
                (decimal)points[i - 1][0], (decimal)points[i - 1][1], (decimal)points[i][0], (decimal)points[i][1]);
        var distance = Math.Max(1500, (int)Math.Round(straight * 1.2));
        return new CatalogPath(points, distance, (int)Math.Ceiling(distance / 75.0), "osrm-foot",
            "Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors");
    }

    public static CatalogRoute Route(string slug, params CatalogPlace[] places) =>
        new(slug, "history", "Исторический Вильнюс", "Подзаголовок", "Описание маршрута", PathFor(places)?.DistanceMeters ?? 1500, PathFor(places)?.DurationMinutes ?? 20, Image(), places, PathFor(places));

    public static Catalog Catalog(params CatalogRoute[] routes) =>
        new(1, DateTimeOffset.Parse("2026-12-07T00:00:00Z"), "test",
            [new CatalogCity("Vilnius", "Вильнюс", "LT", "Q216", 54.687m, 25.28m, routes, "Столица Литвы.", Image())]);

    public static Catalog ValidCatalog() => Catalog(
        Route("history", Place("Q1"), Place("Q2", 54.685m, 25.285m), Place("Q3", 54.69m, 25.29m)));

    public static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.FindRepoRoot(AppContext.BaseDirectory), relative);
}
