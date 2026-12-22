using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class Place
{
    public int Id { get; set; }

    public int CityId { get; set; }

    public string Name { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string Address { get; set; } = null!;

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public string? ImageUrl { get; set; }

    public string? ImageAlt { get; set; }

    public string? SourceUrl { get; set; }

    public string? WikidataId { get; set; }

    public string? ImageAuthor { get; set; }

    public string? ImageLicense { get; set; }

    public string? ImageLicenseUrl { get; set; }

    public string? ImageSourceUrl { get; set; }

    /// <summary>When the importer last fetched this place's data from its sources; null when unknown.</summary>
    public DateTimeOffset? DataCheckedAt { get; set; }

    public virtual City City { get; set; } = null!;

    public virtual ICollection<RoutePlace> RoutePlaces { get; set; } = new List<RoutePlace>();
}
