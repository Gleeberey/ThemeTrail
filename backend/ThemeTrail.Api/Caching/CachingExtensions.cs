using StackExchange.Redis;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Services;

namespace ThemeTrail.Api.Caching;

public static class CachingExtensions
{
    public static bool IsEnabled(IConfiguration configuration)
        => !string.IsNullOrWhiteSpace(configuration[CacheOptions.RedisConnectionStringKey]);

    /// <summary>
    /// Registers the application services decorated with the read-through cache. Without
    /// <c>Redis:ConnectionString</c> the cache is a pass-through and behaviour is unchanged.
    /// </summary>
    public static IServiceCollection AddCatalogServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CacheOptions>(configuration.GetSection("Cache"));

        if (IsEnabled(configuration))
        {
            services.AddSingleton<IConnectionMultiplexer>(provider =>
            {
                var cache = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CacheOptions>>().Value;
                var redis = ConfigurationOptions.Parse(configuration[CacheOptions.RedisConnectionStringKey]!);

                // Never fail start-up or requests because of Redis; keep retrying in the background.
                redis.AbortOnConnectFail = false;
                redis.ConnectTimeout = cache.ConnectTimeoutMs;
                redis.SyncTimeout = cache.CommandTimeoutMs;
                redis.AsyncTimeout = cache.CommandTimeoutMs;
                redis.ClientName = "themetrail-api";

                return ConnectionMultiplexer.Connect(redis);
            });
            services.AddSingleton<ICatalogCache, RedisCatalogCache>();
        }
        else
        {
            services.AddSingleton<ICatalogCache, NoCatalogCache>();
        }

        services.AddScoped<CityService>();
        services.AddScoped<ThemeService>();
        services.AddScoped<RouteService>();
        services.AddScoped<PlaceService>();
        services.AddScoped<ICityService>(p => new CachedCityService(p.GetRequiredService<CityService>(), p.GetRequiredService<ICatalogCache>(), p.GetService<IContentLanguage>()));
        services.AddScoped<IThemeService>(p => new CachedThemeService(p.GetRequiredService<ThemeService>(), p.GetRequiredService<ICatalogCache>(), p.GetService<IContentLanguage>()));
        services.AddScoped<IRouteService>(p => new CachedRouteService(p.GetRequiredService<RouteService>(), p.GetRequiredService<ICatalogCache>(), p.GetService<IContentLanguage>()));
        services.AddScoped<IPlaceService>(p => new CachedPlaceService(p.GetRequiredService<PlaceService>(), p.GetRequiredService<ICatalogCache>(), p.GetService<IContentLanguage>()));

        if (IsEnabled(configuration))
        {
            services.AddHealthChecks().AddCheck<RedisHealthCheck>(
                "redis", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded,
                tags: ["ready"], timeout: TimeSpan.FromSeconds(2));
        }

        return services;
    }
}
