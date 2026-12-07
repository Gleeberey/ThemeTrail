using System.ComponentModel.DataAnnotations;

namespace ThemeTrail.Api.UnitTests.DTOs;

internal static class DtoValidation
{
    public static List<ValidationResult> Validate(object instance)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }
}
