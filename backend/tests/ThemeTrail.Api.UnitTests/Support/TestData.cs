using ThemeTrail.Api.DTOs;

namespace ThemeTrail.Api.UnitTests.Support;

public static class TestData
{
    public static RouteDto Route(int id, int themeId, int cityId = 1) =>
        new(id, cityId, "City", themeId, $"theme-{themeId}", $"route-{id}",
            $"Route {id}", null, "Description", null, null, null, null, null, []);
}
