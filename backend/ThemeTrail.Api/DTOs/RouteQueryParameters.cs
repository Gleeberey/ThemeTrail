using System.ComponentModel.DataAnnotations;

namespace ThemeTrail.Api.DTOs;

public class RouteQueryParameters
{
    [Range(1, int.MaxValue)]
    public int? CityId { get; set; }

    [Range(1, int.MaxValue)]
    public int? ThemeId { get; set; }

    [StringLength(200)]
    public string? Search { get; set; }

    [RegularExpression(
        @"\A(id|title|title-desc)\z",
        ErrorMessage = "Sort must be id, title or title-desc.")]
    public string Sort { get; set; } = "id";
}