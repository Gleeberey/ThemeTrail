using System.ComponentModel.DataAnnotations;
using ThemeTrail.Api.DTOs;

namespace ThemeTrail.Api.UnitTests.DTOs;

public class RecommendationRequestDtoTests
{
    private static RecommendationRequestDto Valid() => new()
    {
        CityId = 1,
        PreferredThemeIds = [1, 2, 3],
        Limit = 5
    };

    [Fact]
    public void Validate_ValidRequest_HasNoErrors()
    {
        Assert.Empty(DtoValidation.Validate(Valid()));
    }

    [Fact]
    public void Validate_DefaultLimitIsFive()
    {
        Assert.Equal(5, new RecommendationRequestDto().Limit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_CityIdBelowOne_IsInvalid(int cityId)
    {
        var dto = Valid();
        dto.CityId = cityId;

        var errors = DtoValidation.Validate(dto);

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(dto.CityId)));
    }

    [Fact]
    public void Validate_EmptyThemes_IsInvalid()
    {
        var dto = Valid();
        dto.PreferredThemeIds = [];

        var errors = DtoValidation.Validate(dto);

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(dto.PreferredThemeIds)));
    }

    [Fact]
    public void Validate_TenThemes_IsValid()
    {
        var dto = Valid();
        dto.PreferredThemeIds = Enumerable.Range(1, 10).ToArray();

        Assert.Empty(DtoValidation.Validate(dto));
    }

    [Fact]
    public void Validate_ElevenThemes_IsInvalid()
    {
        var dto = Valid();
        dto.PreferredThemeIds = Enumerable.Range(1, 11).ToArray();

        Assert.NotEmpty(DtoValidation.Validate(dto));
    }

    [Fact]
    public void Validate_DuplicateThemes_IsInvalid()
    {
        var dto = Valid();
        dto.PreferredThemeIds = [1, 2, 1];

        var errors = DtoValidation.Validate(dto);

        Assert.Contains(errors, e => e.ErrorMessage!.Contains("duplicates"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Validate_NonPositiveThemeId_IsInvalid(int themeId)
    {
        var dto = Valid();
        dto.PreferredThemeIds = [1, themeId];

        var errors = DtoValidation.Validate(dto);

        Assert.Contains(errors, e => e.ErrorMessage!.Contains("positive"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void Validate_LimitBoundaries(int limit, bool expectedValid)
    {
        var dto = Valid();
        dto.Limit = limit;

        Assert.Equal(expectedValid, DtoValidation.Validate(dto).Count == 0);
    }

    [Fact]
    public void Validate_NullThemesViaIValidatableObject_YieldsNothing()
    {
        var dto = Valid();
        dto.PreferredThemeIds = null!;

        var results = dto.Validate(new ValidationContext(dto)).ToList();

        Assert.Empty(results);
    }
}
