using System.Threading.RateLimiting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace ThemeTrail.Api.Admin;

public static class AdminExtensions
{
    public static IServiceCollection AddAdminEndpoints(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.Section));
        services.Configure<AdminOptions>(options =>
        {
            options.PermitLimit = configuration.GetValue("Admin:RateLimit:PermitLimit", options.PermitLimit);
            options.WindowSeconds = configuration.GetValue("Admin:RateLimit:WindowSeconds", options.WindowSeconds);
        });

        // X-Admin-Key authentication scheme + policy, enforced by [Authorize] on the admin controller.
        services.AddAuthentication()
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, AdminApiKeyAuthenticationHandler>(
                AdminApiKey.SchemeName, configureOptions: null);
        services.AddAuthorizationBuilder()
            .AddPolicy(AdminApiKey.AuthorizationPolicy, policy => policy
                .AddAuthenticationSchemes(AdminApiKey.SchemeName)
                .RequireRole(AdminApiKeyAuthenticationHandler.OperatorRole));

        // A small fixed window per client address; applied before the key check so that guessing is throttled.
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
            limiter.AddPolicy(AdminApiKey.RateLimitPolicy, httpContext =>
            {
                var admin = httpContext.RequestServices.GetRequiredService<IOptions<AdminOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, admin.PermitLimit),
                        Window = TimeSpan.FromSeconds(Math.Max(1, admin.WindowSeconds)),
                        QueueLimit = 0
                    });
            });
        });

        return services;
    }

    /// <summary>Documents the X-Admin-Key scheme and marks the admin operations as secured.</summary>
    public static OpenApiOptions AddAdminSecurity(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[AdminApiKey.SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = AdminApiKey.HeaderName,
                Description = "Operator key from the server setting Admin:ApiKey."
            };
            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            if (context.Description.RelativePath?.StartsWith("api/admin/", StringComparison.Ordinal) == true)
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(AdminApiKey.SchemeName, context.Document)] = []
                });
            }

            return Task.CompletedTask;
        });

        return options;
    }
}
