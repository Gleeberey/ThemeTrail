namespace ThemeTrail.DataImporter.Importing;

public sealed record LegacyPlace(int Id, string CityName, string Name, string Address);

public sealed class ImportReport
{
    public int CitiesInserted { get; set; }
    public int CitiesUpdated { get; set; }
    public int CitiesUnchanged { get; set; }
    public int RoutesInserted { get; set; }
    public int RoutesUpdated { get; set; }
    public int RoutesUnchanged { get; set; }
    public int PlacesInserted { get; set; }
    public int PlacesAdopted { get; set; }
    public int PlacesUpdated { get; set; }
    public int PlacesUnchanged { get; set; }
    public int RoutePlacesInserted { get; set; }
    public int RoutePlacesReordered { get; set; }
    public List<LegacyPlace> UnmatchedLegacyPlaces { get; } = [];
    public List<string> OrphanLinks { get; } = [];

    public int TotalChanges =>
        CitiesInserted + CitiesUpdated + RoutesInserted + RoutesUpdated + PlacesInserted + PlacesAdopted + PlacesUpdated
        + RoutePlacesInserted + RoutePlacesReordered;

    public override string ToString() =>
        $"cities +{CitiesInserted} ~{CitiesUpdated} ={CitiesUnchanged}; routes +{RoutesInserted} ~{RoutesUpdated} ={RoutesUnchanged}; "
        + $"places +{PlacesInserted} adopted {PlacesAdopted} ~{PlacesUpdated} ={PlacesUnchanged}; "
        + $"route_places +{RoutePlacesInserted} reordered {RoutePlacesReordered}; "
        + $"unmatched legacy places {UnmatchedLegacyPlaces.Count}; orphan links {OrphanLinks.Count}";
}
