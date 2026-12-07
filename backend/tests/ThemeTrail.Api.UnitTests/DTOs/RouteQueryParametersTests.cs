using ThemeTrail.Api.DTOs;

namespace ThemeTrail.Api.UnitTests.DTOs;

public class RouteQueryParametersTests
{
    [Fact]
    public void Validate_Defaults_AreValid()
    {
        var parameters = new RouteQueryParameters();

        Assert.Empty(DtoValidation.Validate(parameters));
        Assert.Equal("id", parameters.Sort);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Validate_CityIdBelowOne_IsInvalid(int value)
    {
        Assert.NotEmpty(DtoValidation.Validate(new RouteQueryParameters { CityId = value }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Validate_ThemeIdBelowOne_IsInvalid(int value)
    {
        Assert.NotEmpty(DtoValidation.Validate(new RouteQueryParameters { ThemeId = value }));
    }

    [Fact]
    public void Validate_PositiveIds_AreValid()
    {
        var parameters = new RouteQueryParameters { CityId = 1, ThemeId = int.MaxValue };

        Assert.Empty(DtoValidation.Validate(parameters));
    }

    [Fact]
    public void Validate_Search200Chars_IsValid()
    {
        Assert.Empty(DtoValidation.Validate(new RouteQueryParameters { Search = new string('a', 200) }));
    }

    [Fact]
    public void Validate_Search201Chars_IsInvalid()
    {
        Assert.NotEmpty(DtoValidation.Validate(new RouteQueryParameters { Search = new string('a', 201) }));
    }

    [Fact]
    public void Validate_SearchWithNulChar_IsInvalid()
    {
        var errors = DtoValidation.Validate(new RouteQueryParameters { Search = "abc\0def" });

        Assert.Contains(errors, e => e.ErrorMessage!.Contains("NUL"));
    }

    [Fact]
    public void Validate_CyrillicSearch_IsValid()
    {
        Assert.Empty(DtoValidation.Validate(new RouteQueryParameters { Search = "Литературный маршрут" }));
    }

    [Theory]
    [InlineData("id")]
    [InlineData("title")]
    [InlineData("title-desc")]
    public void Validate_KnownSort_IsValid(string sort)
    {
        Assert.Empty(DtoValidation.Validate(new RouteQueryParameters { Sort = sort }));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("ID")]
    [InlineData("id\n")]
    [InlineData("title-asc")]
    public void Validate_UnknownSort_IsInvalid(string sort)
    {
        Assert.NotEmpty(DtoValidation.Validate(new RouteQueryParameters { Sort = sort }));
    }
}
