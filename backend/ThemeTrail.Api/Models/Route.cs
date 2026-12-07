using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class Route
{
    public int Id { get; set; }

    public int CityId { get; set; }

    public int ThemeId { get; set; }

    public string Slug { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string? Subtitle { get; set; }

    public string Description { get; set; } = null!;

    public string? ImageUrl { get; set; }

    public int? DurationMinutes { get; set; }

    public int? DistanceMeters { get; set; }

    public string? ImageAuthor { get; set; }

    public string? ImageLicense { get; set; }

    public string? ImageLicenseUrl { get; set; }

    public string? ImageSourceUrl { get; set; }

    /// <summary>JSON array of [latitude, longitude] pairs (jsonb), computed once by the data importer.</summary>
    public string? WalkingPath { get; set; }

    public string? WalkingPathSource { get; set; }

    public string? WalkingPathAttribution { get; set; }

    public virtual City City { get; set; } = null!;

    public virtual ICollection<RoutePlace> RoutePlaces { get; set; } = new List<RoutePlace>();

    public virtual Theme Theme { get; set; } = null!;
}
