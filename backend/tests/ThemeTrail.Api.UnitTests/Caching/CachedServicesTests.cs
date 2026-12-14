using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using StackExchange.Redis;
using ThemeTrail.Api.Caching;
using ThemeTrail.Api.DTOs;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.UnitTests.Caching;

public class CachedServicesTests
{
    /// <summary>A cache that runs the factory and records the scope and name it was asked for.</summary>
    private sealed class RecordingCache : ICatalogCache
    {
        public List<(string Scope, string Name)> Requests { get; } = [];

        public Task<T?> GetOrCreateAsync<T>(
            string scope, string name, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken,
            TimeSpan? timeToLive = null)
            where T : class
        {
            Requests.Add((scope, name));
            return factory(cancellationToken);
        }

        public Task InvalidateCityAsync(int cityId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private readonly RecordingCache _cache = new();

    [Fact]
    public async Task Cities_AreCachedGlobally()
    {
        var inner = Substitute.For<ICityService>();
        IReadOnlyList<CityDto> cities = [new CityDto(1, "Vilnius", "LT")];
        inner.GetCitiesAsync(Arg.Any<CancellationToken>()).Returns(cities);

        var result = await new CachedCityService(inner, _cache).GetCitiesAsync(CancellationToken.None);

        Assert.Same(cities, result);
        Assert.Equal([(CacheScopes.Global, "cities:lang:ru")], _cache.Requests);
    }

    [Fact]
    public async Task Themes_AndThemeBySlug_AreCachedGlobally()
    {
        var inner = Substitute.For<IThemeService>();
        inner.GetThemesAsync(Arg.Any<CancellationToken>()).Returns([]);
        inner.GetThemeBySlugAsync("history", Arg.Any<CancellationToken>()).Returns(new ThemeDto(1, "history", "H", "d", "i"));
        var service = new CachedThemeService(inner, _cache);

        await service.GetThemesAsync(CancellationToken.None);
        var theme = await service.GetThemeBySlugAsync("history", CancellationToken.None);

        Assert.Equal(1, theme!.Id);
        Assert.Equal([(CacheScopes.Global, "themes:lang:ru"), (CacheScopes.Global, "theme:history:lang:ru")], _cache.Requests);
    }

    [Fact]
    public async Task Places_AreScopedByCity_AndPlaceByIdBypassesTheCache()
    {
        var inner = Substitute.For<IPlaceService>();
        inner.GetPlacesAsync(Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns([]);
        var service = new CachedPlaceService(inner, _cache);

        await service.GetPlacesAsync(3, CancellationToken.None);
        await service.GetPlacesAsync(null, CancellationToken.None);
        await service.GetPlaceByIdAsync(5, CancellationToken.None);

        Assert.Equal([(CacheScopes.City(3), "places:lang:ru"), (CacheScopes.Global, "places:lang:ru")], _cache.Requests);
        await inner.Received(1).GetPlaceByIdAsync(5, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Routes_AreScopedByCity_KeyedByFilters_AndSearchBypassesTheCache()
    {
        var inner = Substitute.For<IRouteService>();
        inner.GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>()).Returns([]);
        inner.GetRouteByIdAsync(9, Arg.Any<CancellationToken>()).Returns((RouteDto?)null);
        var service = new CachedRouteService(inner, _cache);

        await service.GetRoutesAsync(new RouteQueryParameters { CityId = 2, ThemeId = 3, Sort = "title" }, CancellationToken.None);
        await service.GetRoutesAsync(new RouteQueryParameters(), CancellationToken.None);
        await service.GetRoutesAsync(new RouteQueryParameters { CityId = 2, Search = "castle" }, CancellationToken.None);
        await service.GetRouteByIdAsync(9, CancellationToken.None);

        Assert.Equal(
            [
                (CacheScopes.City(2), "routes:t3:stitle:lang:ru"),
                (CacheScopes.Global, "routes:t-:sid:lang:ru"),
                (CacheScopes.Global, "route:9:lang:ru")
            ],
            _cache.Requests);
        await inner.Received(3).GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EveryEntry_IsStoredPerContentLanguage()
    {
        var language = new FixedContentLanguage("de");
        var cities = Substitute.For<ICityService>();
        cities.GetCitiesAsync(Arg.Any<CancellationToken>()).Returns([]);
        var themes = Substitute.For<IThemeService>();
        themes.GetThemesAsync(Arg.Any<CancellationToken>()).Returns([]);
        var places = Substitute.For<IPlaceService>();
        places.GetPlacesAsync(Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns([]);
        var routes = Substitute.For<IRouteService>();
        routes.GetRoutesAsync(Arg.Any<RouteQueryParameters>(), Arg.Any<CancellationToken>()).Returns([]);

        await new CachedCityService(cities, _cache, language).GetCitiesAsync(CancellationToken.None);
        await new CachedThemeService(themes, _cache, language).GetThemesAsync(CancellationToken.None);
        await new CachedThemeService(themes, _cache, language).GetThemeBySlugAsync("history", CancellationToken.None);
        await new CachedPlaceService(places, _cache, language).GetPlacesAsync(1, CancellationToken.None);
        await new CachedRouteService(routes, _cache, language).GetRoutesAsync(new RouteQueryParameters(), CancellationToken.None);
        await new CachedRouteService(routes, _cache, language).GetRouteByIdAsync(4, CancellationToken.None);

        Assert.All(_cache.Requests, request => Assert.EndsWith(":lang:de", request.Name));
        Assert.Equal(6, _cache.Requests.Count);
    }

    [Fact]
    public void WithoutRedisConfiguration_CachingIsDisabled_AndServicesStillResolve()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddScoped(_ => new ThemeTrail.Api.Data.ThemeTrailDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<ThemeTrail.Api.Data.ThemeTrailDbContext>()
                .UseNpgsql("Host=x").Options));
        services.AddLogging();
        services.AddCatalogServices(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<NoCatalogCache>(provider.GetRequiredService<ICatalogCache>());
        Assert.IsType<CachedCityService>(scope.ServiceProvider.GetRequiredService<ICityService>());
        Assert.False(CachingExtensions.IsEnabled(configuration));
    }

    [Fact]
    public void WithRedisConfiguration_RegistersRedisCacheAndHealthCheck_WithoutConnectingFailing()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Redis:ConnectionString"] = "127.0.0.1:1",
                ["Cache:ConnectTimeoutMs"] = "50"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCatalogServices(configuration);

        using var provider = services.BuildServiceProvider();

        // AbortOnConnectFail=false: an unreachable Redis does not throw at start-up.
        Assert.IsType<RedisCatalogCache>(provider.GetRequiredService<ICatalogCache>());
        Assert.True(CachingExtensions.IsEnabled(configuration));
    }

    [Fact]
    public async Task RedisHealthCheck_IsDegradedWhenDisconnected_HealthyWhenPingSucceeds_DegradedWhenPingFails()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(db);
        var check = new RedisHealthCheck(redis);
        var context = new HealthCheckContext();

        redis.IsConnected.Returns(false);
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(context)).Status);

        redis.IsConnected.Returns(true);
        db.PingAsync(Arg.Any<CommandFlags>()).Returns(TimeSpan.FromMilliseconds(1));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(context)).Status);

        db.PingAsync(Arg.Any<CommandFlags>()).Returns<Task<TimeSpan>>(_ => throw new RedisException("slow"));
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(context)).Status);
    }
}
