using Microsoft.Extensions.Options;
using ThemeTrail.DataImporter;
using ThemeTrail.DataImporter.Models;

namespace ThemeTrail.EnrichmentService.Processing;

/// <summary>Curated route definitions (data/curation/routes.json), loaded once on first use.</summary>
public interface IRouteDefinitionsProvider
{
    Task<CityDefinition?> FindCityAsync(string name, string countryCode, CancellationToken ct);
}

public sealed class FileRouteDefinitionsProvider(IOptions<EnrichmentOptions> options) : IRouteDefinitionsProvider
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private RouteDefinitions? _definitions;

    public async Task<CityDefinition?> FindCityAsync(string name, string countryCode, CancellationToken ct)
    {
        var definitions = await LoadAsync(ct);
        return definitions.Cities.FirstOrDefault(c =>
            string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<RouteDefinitions> LoadAsync(CancellationToken ct)
    {
        if (_definitions is not null) return _definitions;
        await _gate.WaitAsync(ct);
        try
        {
            if (_definitions is not null) return _definitions;
            var path = Path.GetFullPath(options.Value.RoutesFile);
            _definitions = Json.Read<RouteDefinitions>(await File.ReadAllTextAsync(path, ct));
            return _definitions;
        }
        finally
        {
            _gate.Release();
        }
    }
}
