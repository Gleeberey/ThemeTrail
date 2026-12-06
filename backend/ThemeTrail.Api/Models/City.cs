using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class City
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string CountryCode { get; set; } = null!;

    public virtual ICollection<Place> Places { get; set; } = new List<Place>();

    public virtual ICollection<Route> Routes { get; set; } = new List<Route>();
}
