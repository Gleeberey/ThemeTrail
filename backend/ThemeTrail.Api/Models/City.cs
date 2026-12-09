using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class City
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string CountryCode { get; set; } = null!;

    public string? NameRu { get; set; }

    public string? WikidataId { get; set; }

    public string? Description { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public string? ImageUrl { get; set; }

    public string? ImageAuthor { get; set; }

    public string? ImageLicense { get; set; }

    public string? ImageLicenseUrl { get; set; }

    public string? ImageSourceUrl { get; set; }

    public virtual ICollection<Place> Places { get; set; } = new List<Place>();

    public virtual ICollection<Route> Routes { get; set; } = new List<Route>();
}
