using System.ComponentModel.DataAnnotations;

namespace ThemeTrail.Api.DTOs;

public class RecommendationRequestDto : IValidatableObject
{
    [Range(1, int.MaxValue)]
    public int CityId { get; set; }

    [Required]
    [MinLength(1)]
    [MaxLength(10)]
    public int[] PreferredThemeIds { get; set; } = [];

    [Range(1, 20)]
    public int Limit { get; set; } = 5;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (PreferredThemeIds is null)
        {
            yield break;
        }

        if (PreferredThemeIds.Any(id => id <= 0))
        {
            yield return new ValidationResult(
                "Theme IDs must be positive integers.",
                new[] { nameof(PreferredThemeIds) });
        }

        if (PreferredThemeIds.Distinct().Count() !=
            PreferredThemeIds.Length)
        {
            yield return new ValidationResult(
                "Preferred themes must not contain duplicates.",
                new[] { nameof(PreferredThemeIds) });
        }
    }
}

public record RecommendedRouteDto(
    int PreferenceRank,
    RouteDto Route
);