using System.Security.Cryptography;
using System.Text;

namespace ThemeTrail.Api.Admin;

public static class AdminApiKey
{
    public const string HeaderName = "X-Admin-Key";
    public const string SchemeName = "AdminApiKey";
    public const string RateLimitPolicy = "admin-refresh";
    public const string AuthorizationPolicy = "catalog-operator";

    /// <summary>
    /// Constant-time comparison. Both values are hashed first so that neither the content nor the
    /// length of the configured key can be inferred from response timing.
    /// </summary>
    public static bool IsValid(string? provided, string? configured)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(configured))
        {
            return false;
        }

        var a = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }
}
