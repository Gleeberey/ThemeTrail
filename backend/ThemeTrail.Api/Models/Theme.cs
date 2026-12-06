using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class Theme
{
    public int Id { get; set; }

    public string Slug { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public string? Icon { get; set; }

    public virtual ICollection<Route> Routes { get; set; } = new List<Route>();
}
