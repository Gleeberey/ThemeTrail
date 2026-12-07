using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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

    // The database is not reached on the paths tested here (authorization and availability checks).
    private static ThemeTrailDbContext Db()
        => new(new DbContextOptionsBuilder<ThemeTrailDbContext>().UseNpgsql("Host=127.0.0.1;Port=1").Options);

    private AdminCatalogController Controller(string? configuredKey, string? headerValue = null, bool multipleHeaders = false)
    {
        _publisher.IsEnabled.Returns(true);
        var controller = new AdminCatalogController(
            Db(), _publisher, Options.Create(new AdminOptions { ApiKey = configuredKey })).WithContext();
        if (headerValue is not null)
        {
            controller.Request.Headers[AdminApiKey.HeaderName] =
                multipleHeaders ? new[] { headerValue, headerValue } : new[] { headerValue };
        }

        return controller;
    }

    private static int Status(ActionResult<RefreshAcceptedDto> result)
        => Assert.IsType<ObjectResult>(result.Result).StatusCode!.Value;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task NoConfiguredKey_HidesTheEndpoint_EvenWithAHeader(string? configured)
        => Assert.Equal(404, Status(await Controller(configured, "anything").RefreshCity(1, CancellationToken.None)));

    [Fact]
    public async Task MissingHeader_Returns401()
        => Assert.Equal(401, Status(await Controller("secret").RefreshCity(1, CancellationToken.None)));

    [Fact]
    public async Task DuplicatedHeader_Returns401()
        => Assert.Equal(401, Status(await Controller("secret", "secret", multipleHeaders: true).RefreshCity(1, CancellationToken.None)));

    [Fact]
    public async Task WrongKey_Returns403_AndNothingIsPublished()
    {
        Assert.Equal(403, Status(await Controller("secret", "wrong").RefreshCity(1, CancellationToken.None)));
        await _publisher.DidNotReceiveWithAnyArgs().PublishRefreshAsync(default, default, default);
    }

    [Fact]
    public async Task ValidKey_WithMessagingDisabled_Returns503()
    {
        var controller = Controller("secret", "secret");
        _publisher.IsEnabled.Returns(false);

        Assert.Equal(503, Status(await controller.RefreshCity(1, CancellationToken.None)));
    }
}
