using System.ComponentModel.DataAnnotations;

namespace ThemeTrail.Api.DTOs;

public class RouteQueryParameters
{
    [Range(1, int.MaxValue)]
    public int? CityId { get; set; }

    [Range(1, int.MaxValue)]
    public int? ThemeId { get; set; }

    // PostgreSQL text cannot contain NUL (0x00); reject it as a 400
    // instead of letting the database throw a 500.
    [StringLength(200)]
    [RegularExpression(
        @"\A[^\x00]*\z",
        ErrorMessage = "Search must not contain NUL characters.")]
    public string? Search { get; set; }

    [RegularExpression(
        @"\A(id|title|title-desc)\z",
        ErrorMessage = "Sort must be id, title or title-desc.")]
    public string Sort { get; set; } = "id";
}