using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ThemeTrail.Api.Admin;

/// <summary>
/// Authenticates operators by the <c>X-Admin-Key</c> header so that the admin endpoints can be protected with the
/// standard <c>[Authorize]</c> pipeline. Responses keep the documented contract:
/// 404 when no key is configured (the endpoint is hidden), 401 when the header is missing or repeated,
/// 403 when the key is wrong. All of them are RFC 9457 Problem Details.
/// </summary>
public sealed class AdminApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<AdminOptions> adminOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string OperatorRole = "CatalogOperator";

    private enum Outcome
    {
        Disabled,
        MissingKey,
        InvalidKey
    }

    private Outcome _outcome = Outcome.MissingKey;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var configuredKey = adminOptions.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            _outcome = Outcome.Disabled;
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!Request.Headers.TryGetValue(AdminApiKey.HeaderName, out var provided) || provided.Count != 1)
        {
            _outcome = Outcome.MissingKey;
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!AdminApiKey.IsValid(provided[0], configuredKey))
        {
            _outcome = Outcome.InvalidKey;
            return Task.FromResult(AuthenticateResult.Fail("The admin key is not valid."));
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "operator"), new Claim(ClaimTypes.Role, OperatorRole)],
            Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) => _outcome switch
    {
        Outcome.Disabled => WriteProblemAsync(StatusCodes.Status404NotFound, "Not Found", "Resource not found"),
        Outcome.InvalidKey => WriteProblemAsync(StatusCodes.Status403Forbidden, "Forbidden", "The admin key is not valid."),
        _ => WriteProblemAsync(
            StatusCodes.Status401Unauthorized,
            "Unauthorized",
            $"The {AdminApiKey.HeaderName} header is required.")
    };

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => WriteProblemAsync(StatusCodes.Status403Forbidden, "Forbidden", "The admin key is not valid.");

    private async Task WriteProblemAsync(int statusCode, string title, string detail)
    {
        Response.StatusCode = statusCode;
        var problem = new ProblemDetails { Status = statusCode, Title = title, Detail = detail };
        var problems = Context.RequestServices.GetService<IProblemDetailsService>();
        if (problems is null || !await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = Context,
            ProblemDetails = problem
        }))
        {
            await Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
        }
    }
}
