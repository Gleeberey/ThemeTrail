using System;
using System.Collections.Generic;

namespace ThemeTrail.Api.Models;

public partial class RoutePlace
{
    public int RouteId { get; set; }

    public int PlaceId { get; set; }

    public int VisitOrder { get; set; }

    public virtual Place Place { get; set; } = null!;

    public virtual Route Route { get; set; } = null!;
}
