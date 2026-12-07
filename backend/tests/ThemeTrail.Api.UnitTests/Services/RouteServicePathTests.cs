using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.UnitTests.Services;

public class RouteServicePathTests
{
    private const string Attribution = "Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors";

    [Fact]
    public void ToPathDto_MapsStoredJsonToTheContract()
    {
        var path = RouteService.ToPathDto("[[54.68, 25.28], [54.69, 25.29]]", "osrm-foot", Attribution, 2140, 31);

        Assert.NotNull(path);
        Assert.Equal(2, path.Coordinates.Count);
        Assert.Equal([54.68, 25.28], path.Coordinates[0]);
        Assert.Equal([54.69, 25.29], path.Coordinates[1]);
        Assert.Equal(2140, path.DistanceMeters);
        Assert.Equal(31, path.DurationMinutes);
        Assert.Equal("osrm-foot", path.Source);
        Assert.Equal(Attribution, path.Attribution);
    }

    [Fact]
    public void ToPathDto_UsesZeroWhenRouteMetricsAreMissing()
    {
        var path = RouteService.ToPathDto("[[1, 1], [2, 2]]", "osrm-foot", Attribution, null, null);

        Assert.NotNull(path);
        Assert.Equal(0, path.DistanceMeters);
        Assert.Equal(0, path.DurationMinutes);
    }

    [Theory]
    [InlineData(null, "osrm-foot", "a")]
    [InlineData("", "osrm-foot", "a")]
    [InlineData("[[1, 1], [2, 2]]", null, "a")]
    [InlineData("[[1, 1], [2, 2]]", "osrm-foot", null)]
    [InlineData("null", "osrm-foot", "a")]
    [InlineData("[[1, 1]]", "osrm-foot", "a")]
    public void ToPathDto_ReturnsNull_WhenThereIsNoUsablePath(string? json, string? source, string? attribution) =>
        Assert.Null(RouteService.ToPathDto(json, source, attribution, 100, 2));
}
