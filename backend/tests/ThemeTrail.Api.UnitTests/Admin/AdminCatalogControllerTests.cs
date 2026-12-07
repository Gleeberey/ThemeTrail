using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using ThemeTrail.Api.Admin;
using ThemeTrail.Api.Data;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Api.UnitTests.Controllers;

namespace ThemeTrail.Api.UnitTests.Admin;

public class AdminApiKeyTests
{
    [Theory]
    [InlineData("secret", "secret", true)]
    [InlineData("Secret", "secret", false)]
    [InlineData("secret ", "secret", false)]
    [InlineData("", "secret", false)]
    [InlineData(null, "secret", false)]
    [InlineData("secret", "", false)]
    [InlineData("secret", null, false)]
    [InlineData("", "", false)]
    public void IsValid_ComparesExactly_AndRejectsEmptyValues(string? provided, string? configured, bool expected)
        => Assert.Equal(expected, AdminApiKey.IsValid(provided, configured));
}

public class AdminCatalogControllerTests
{
    private readonly ICatalogRefreshPublisher _publisher = Substitute.For<ICatalogRefreshPublisher>();

    // The database is not reached on the paths tested here (availability checks).
    private static ThemeTrailDbContext Db()
        => new(new DbContextOptionsBuilder<ThemeTrailDbContext>().UseNpgsql("Host=127.0.0.1;Port=1").Options);

    [Fact]
    public async Task MessagingDisabled_Returns503_AndNothingIsPublished()
    {
        _publisher.IsEnabled.Returns(false);
        var controller = new AdminCatalogController(Db(), _publisher).WithContext();

        var result = await controller.RefreshCity(1, CancellationToken.None);

        Assert.Equal(503, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        await _publisher.DidNotReceiveWithAnyArgs().PublishRefreshAsync(default, default, default);
    }

    [Fact]
    public void Controller_IsProtectedByTheOperatorPolicy()
    {
        var authorize = Assert.Single(
            typeof(AdminCatalogController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
        Assert.Equal(AdminApiKey.AuthorizationPolicy, ((AuthorizeAttribute)authorize).Policy);
    }
}

public class AdminApiKeyAuthenticationHandlerTests
{
    private static async Task<(AuthenticateResult Result, DefaultHttpContext Context, AdminApiKeyAuthenticationHandler Handler)>
        Authenticate(string? configuredKey, params string[] headerValues)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        if (headerValues.Length > 0)
        {
            context.Request.Headers[AdminApiKey.HeaderName] = headerValues;
        }

        var schemeOptions = Substitute.For<IOptionsMonitor<AuthenticationSchemeOptions>>();
        schemeOptions.Get(Arg.Any<string>()).Returns(new AuthenticationSchemeOptions());
        var handler = new AdminApiKeyAuthenticationHandler(
            schemeOptions,
            NullLoggerFactory.Instance,
            UrlEncoder.Default,
            Options.Create(new AdminOptions { ApiKey = configuredKey }));
        await handler.InitializeAsync(
            new AuthenticationScheme(AdminApiKey.SchemeName, null, typeof(AdminApiKeyAuthenticationHandler)),
            context);

        return (await handler.AuthenticateAsync(), context, handler);
    }

    private static async Task<int> ChallengeStatus(string? configuredKey, params string[] headerValues)
    {
        var (_, context, handler) = await Authenticate(configuredKey, headerValues);
        await handler.ChallengeAsync(new AuthenticationProperties());

        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(context.Response.StatusCode, body.RootElement.GetProperty("status").GetInt32());
        return context.Response.StatusCode;
    }

    [Fact]
    public async Task ValidKey_AuthenticatesAnOperator()
    {
        var (result, _, _) = await Authenticate("secret", "secret");

        Assert.True(result.Succeeded);
        Assert.True(result.Principal!.IsInRole(AdminApiKeyAuthenticationHandler.OperatorRole));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task NoConfiguredKey_HidesTheEndpoint_EvenWithAHeader(string? configured)
    {
        Assert.True((await Authenticate(configured, "anything")).Result.None);
        Assert.Equal(404, await ChallengeStatus(configured, "anything"));
    }

    [Fact]
    public async Task MissingHeader_Returns401()
    {
        Assert.True((await Authenticate("secret")).Result.None);
        Assert.Equal(401, await ChallengeStatus("secret"));
    }

    [Fact]
    public async Task DuplicatedHeader_Returns401()
        => Assert.Equal(401, await ChallengeStatus("secret", "secret", "secret"));

    [Fact]
    public async Task WrongKey_FailsAuthentication_AndReturns403()
    {
        var (result, _, _) = await Authenticate("secret", "wrong");

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Failure);
        Assert.Equal(403, await ChallengeStatus("secret", "wrong"));
    }

    [Fact]
    public async Task Forbid_Returns403()
    {
        var (_, context, handler) = await Authenticate("secret", "secret");
        await handler.ForbidAsync(new AuthenticationProperties());

        Assert.Equal(403, context.Response.StatusCode);
    }
}
