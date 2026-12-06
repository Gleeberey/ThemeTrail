namespace ThemeTrail.Api.Middleware;

public sealed class CorrelationIdMiddleware(
    RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";

    private const int MaxCorrelationIdLength = 64;

    private static readonly object ItemKey = new();

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context);

        context.Items[ItemKey] = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] =
                correlationId;

            return Task.CompletedTask;
        });

        await next(context);
    }

    public static string? GetCorrelationId(HttpContext context)
    {
        return context.Items.TryGetValue(ItemKey, out var value)
            ? value as string
            : null;
    }

    private static string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(
                HeaderName, out var values)
            && values.Count == 1)
        {
            var candidate = values[0];

            if (candidate is not null
                && candidate.Length > 0
                && candidate.Length <= MaxCorrelationIdLength
                && candidate.All(character =>
                    char.IsAsciiLetterOrDigit(character)
                    || character == '-'
                    || character == '_'))
            {
                return candidate;
            }
        }

        return Guid.NewGuid().ToString("N");
    }
}