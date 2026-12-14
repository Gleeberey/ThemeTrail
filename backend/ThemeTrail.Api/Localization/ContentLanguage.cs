using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ThemeTrail.Api.Localization;

/// <summary>Languages of the catalogue content. Russian is the base language: it is stored in the main tables and
/// is the fallback for every text that has no translation.</summary>
public static class ContentLanguages
{
    public const string Base = "ru";

    public const string QueryParameter = "lang";

    /// <summary>Names of places missing in the requested (non-Russian) language fall back to English first.</summary>
    public const string NameFallback = "en";

    public static readonly IReadOnlyList<string> Supported = ["en", "ru", "lt", "pl", "de", "it", "fr", "es"];

    /// <summary>Parses a language code; an absent value means the base language. Case is ignored.</summary>
    public static bool TryParse(string? value, out string language)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            language = Base;
            return true;
        }

        var normalized = value.Trim().ToLowerInvariant();
        language = Supported.Contains(normalized) ? normalized : Base;
        return Supported.Contains(normalized);
    }
}

/// <summary>The content language of the current request.</summary>
public interface IContentLanguage
{
    string Code { get; }
}

/// <summary>A fixed language: the default for services created outside a request and in tests.</summary>
public sealed class FixedContentLanguage(string code) : IContentLanguage
{
    public static readonly FixedContentLanguage Base = new(ContentLanguages.Base);

    public string Code { get; } = code;
}

/// <summary>Reads the language from the <c>lang</c> query parameter. Invalid values are rejected earlier by
/// <see cref="ContentLanguageValidationFilter"/>, so here they can only mean the base language.</summary>
public sealed class RequestContentLanguage(IHttpContextAccessor accessor) : IContentLanguage
{
    public string Code
    {
        get
        {
            ContentLanguages.TryParse(accessor.HttpContext?.Request.Query[ContentLanguages.QueryParameter], out var language);
            return language;
        }
    }
}

/// <summary>Answers 400 with a validation problem when the <c>lang</c> parameter names an unsupported language.</summary>
public sealed class ContentLanguageValidationFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        var query = context.HttpContext.Request.Query;
        if (!query.TryGetValue(ContentLanguages.QueryParameter, out var values)
            || (values.Count == 1 && ContentLanguages.TryParse(values[0], out _)))
        {
            return;
        }

        context.ModelState.AddModelError(
            ContentLanguages.QueryParameter,
            $"lang must be one of: {string.Join(", ", ContentLanguages.Supported)}.");
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(context.HttpContext, context.ModelState, StatusCodes.Status400BadRequest);
        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status400BadRequest };
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}

public static class ContentLanguageExtensions
{
    public static IServiceCollection AddContentLanguage(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IContentLanguage, RequestContentLanguage>();
        services.Configure<MvcOptions>(options => options.Filters.Add<ContentLanguageValidationFilter>());
        return services;
    }
}
