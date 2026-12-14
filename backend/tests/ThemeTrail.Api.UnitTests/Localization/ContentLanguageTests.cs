using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ThemeTrail.Api.Localization;
using ThemeTrail.Api.Weather;

namespace ThemeTrail.Api.UnitTests.Localization;

public class ContentLanguageTests
{
    [Theory]
    [InlineData(null, "ru")]
    [InlineData("", "ru")]
    [InlineData("  ", "ru")]
    [InlineData("en", "en")]
    [InlineData("EN", "en")]
    [InlineData(" lt ", "lt")]
    [InlineData("es", "es")]
    public void TryParse_AcceptsSupportedLanguages(string? value, string expected)
    {
        Assert.True(ContentLanguages.TryParse(value, out var language));
        Assert.Equal(expected, language);
    }

    [Theory]
    [InlineData("xx")]
    [InlineData("en-US")]
    [InlineData("english")]
    public void TryParse_RejectsOtherValues_AndReturnsTheBaseLanguage(string value)
    {
        Assert.False(ContentLanguages.TryParse(value, out var language));
        Assert.Equal(ContentLanguages.Base, language);
    }

    [Fact]
    public void SupportedLanguages_AreTheEightInterfaceLanguages()
        => Assert.Equal(["en", "ru", "lt", "pl", "de", "it", "fr", "es"], ContentLanguages.Supported);

    private static HttpContext Context(string query)
    {
        var services = new ServiceCollection().AddLogging().AddMvcCore().Services.BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services, Request = { QueryString = new QueryString(query) } };
    }

    [Theory]
    [InlineData("", "ru")]
    [InlineData("?lang=fr", "fr")]
    [InlineData("?lang=PL", "pl")]
    [InlineData("?lang=zz", "ru")]
    public void RequestContentLanguage_ReadsTheQuery(string query, string expected)
    {
        var accessor = new HttpContextAccessor { HttpContext = Context(query) };
        Assert.Equal(expected, new RequestContentLanguage(accessor).Code);
    }

    [Fact]
    public void RequestContentLanguage_OutsideARequest_IsTheBaseLanguage()
        => Assert.Equal("ru", new RequestContentLanguage(new HttpContextAccessor()).Code);

    private static ActionExecutingContext Executing(string query)
    {
        var action = new ActionContext(Context(query), new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller: new object());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?lang=de")]
    [InlineData("?cityId=1&lang=it")]
    public void Filter_LetsValidRequestsThrough(string query)
    {
        var context = Executing(query);
        new ContentLanguageValidationFilter().OnActionExecuting(context);
        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData("?lang=xx")]
    [InlineData("?lang=en&lang=de")]
    public void Filter_RejectsUnsupportedLanguages_WithAValidationProblem(string query)
    {
        var context = Executing(query);
        var filter = new ContentLanguageValidationFilter();
        filter.OnActionExecuting(context);
        filter.OnActionExecuted(new ActionExecutedContext(context, [], controller: new object()));

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(400, result.StatusCode);
        var problem = Assert.IsType<ValidationProblemDetails>(result.Value);
        Assert.Contains("lang", problem.Errors.Keys);
    }

    [Fact]
    public void AddContentLanguage_RegistersTheRequestLanguageAndTheFilter()
    {
        var services = new ServiceCollection().AddContentLanguage();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<RequestContentLanguage>(scope.ServiceProvider.GetRequiredService<IContentLanguage>());
        var mvc = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MvcOptions>>().Value;
        Assert.Contains(mvc.Filters, f => f is TypeFilterAttribute t && t.ImplementationType == typeof(ContentLanguageValidationFilter));
    }

    [Theory]
    [InlineData(WalkingAdvice.Codes.Thunderstorm, "гроза")]
    [InlineData(WalkingAdvice.Codes.Good, "хорошее время")]
    [InlineData(WalkingAdvice.Codes.Fog, "Туман")]
    public void WalkingAdvice_Text_IsTheRussianTextOfTheCode(string code, string fragment)
        => Assert.Contains(fragment, WalkingAdvice.Text(code));

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public void WalkingAdvice_Text_OfAnUnknownCode_IsNull(string? code) => Assert.Null(WalkingAdvice.Text(code));
}
