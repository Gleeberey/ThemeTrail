namespace ThemeTrail.Api.Models;

// Translations of the catalogue content (migration 006). Russian lives in the base tables.

public class CityTranslation
{
    public int CityId { get; set; }
    public string Locale { get; set; } = null!;
    public string? Name { get; set; }
    public string? NameSource { get; set; }
    public string? Description { get; set; }
    public string? DescriptionSource { get; set; }
}

public class ThemeTranslation
{
    public int ThemeId { get; set; }
    public string Locale { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string Source { get; set; } = null!;
}

public class RouteTranslation
{
    public int RouteId { get; set; }
    public string Locale { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? Subtitle { get; set; }
    public string Description { get; set; } = null!;
    public string Source { get; set; } = null!;
}

public class PlaceTranslation
{
    public int PlaceId { get; set; }
    public string Locale { get; set; } = null!;
    public string? Name { get; set; }
    public string? NameSource { get; set; }
    public string? Description { get; set; }
    public string? DescriptionSource { get; set; }
}

public partial class City
{
    public virtual ICollection<CityTranslation> Translations { get; set; } = new List<CityTranslation>();
}

public partial class Theme
{
    public virtual ICollection<ThemeTranslation> Translations { get; set; } = new List<ThemeTranslation>();
}

public partial class Route
{
    public virtual ICollection<RouteTranslation> Translations { get; set; } = new List<RouteTranslation>();
}

public partial class Place
{
    public virtual ICollection<PlaceTranslation> Translations { get; set; } = new List<PlaceTranslation>();
}
