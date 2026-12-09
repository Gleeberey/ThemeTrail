using System.Net;
using System.Text;
using ThemeTrail.DataImporter.Fetching;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.EnrichmentService.Tests;

/// <summary>Offline catalog fixtures (the tests never reach Wikidata, Commons or OSRM).</summary>
public static class TestData
{
    public const string CityName = "Vilnius";
    public const string CountryCode = "LT";

    public static CatalogImage Image() =>
        new("File.jpg", "https://upload.wikimedia.org/x.jpg", "https://commons.wikimedia.org/wiki/File:File.jpg",
            "Jane Doe", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0");

    public static CatalogPlace Place(string qid, decimal lat, decimal lon) =>
        new(qid, "Место " + qid, "wikidata-label-ru", "Описание", "Street 1, Vilnius", "wikidata-P6375", lat, lon,
            "https://ru.wikipedia.org/wiki/X", $"https://www.wikidata.org/wiki/{qid}", Image(), null);

    public static CatalogPath Path(IReadOnlyList<CatalogPlace> places)
    {
        var points = places.Select(p => new[] { (double)p.Latitude!.Value, (double)p.Longitude!.Value }).ToList();
        double straight = 0;
        for (var i = 1; i < points.Count; i++)
            straight += RouteMetrics.HaversineMeters(
                (decimal)points[i - 1][0], (decimal)points[i - 1][1], (decimal)points[i][0], (decimal)points[i][1]);
        var distance = Math.Max(1500, (int)Math.Round(straight * 1.2));
        return new CatalogPath(points, distance, (int)Math.Ceiling(distance / 75.0), "osrm-foot",
            "Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors");
    }

    /// <summary>A valid one-route catalog of Vilnius with three places, using the given Wikidata ids.</summary>
    public static Catalog ValidCatalog(string first = "Q900001", string second = "Q900002", string third = "Q900003")
    {
        CatalogPlace[] places =
        [
            Place(first, 54.68m, 25.28m), Place(second, 54.685m, 25.285m), Place(third, 54.69m, 25.29m),
        ];
        var path = Path(places);
        var route = new CatalogRoute("history", "history", "Исторический Вильнюс", "Подзаголовок", "Описание маршрута",
            path.DistanceMeters, path.DurationMinutes, Image(), places, path);
        return new Catalog(1, DateTimeOffset.Parse("2026-12-07T00:00:00Z"), "test",
            [new CatalogCity(CityName, "Вильнюс", CountryCode, "Q216", 54.687m, 25.28m, [route], "Столица Литвы.", Image())]);
    }

    public static CityDefinition CityDefinition() =>
        new(CityName, CountryCode, "Q216", []);
}

/// <summary>Scripted HttpMessageHandler used to prove that no real network access is needed.</summary>
public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
