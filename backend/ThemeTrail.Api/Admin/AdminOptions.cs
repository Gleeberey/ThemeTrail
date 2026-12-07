namespace ThemeTrail.Api.Admin;

/// <summary>
/// Admin settings (<c>Admin:*</c>). <c>Admin:ApiKey</c> must come from a secret store or the
/// environment (<c>Admin__ApiKey</c>), never from a committed file. Without it the admin endpoints do not exist (404).
/// </summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    public string? ApiKey { get; set; }

    /// <summary>Refresh requests allowed per client per window (<c>Admin:RateLimit:PermitLimit</c>).</summary>
    public int PermitLimit { get; set; } = 5;

    /// <summary>Length of the rate-limit window in seconds (<c>Admin:RateLimit:WindowSeconds</c>).</summary>
    public int WindowSeconds { get; set; } = 60;
}
