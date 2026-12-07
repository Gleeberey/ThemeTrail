using System.Text.RegularExpressions;

namespace ThemeTrail.DataImporter.Commons;

/// <summary>
/// Decides whether a Commons license is acceptable. Allowed: CC BY, CC BY-SA (any version, any port),
/// CC0 and public domain. Everything else (NC, ND, GFDL-only, fair use, unknown) is rejected.
/// </summary>
public static partial class LicenseRules
{
    [GeneratedRegex(@"^CC[ -]BY(-SA)?([ -]\d\.\d)?( [A-Za-z]{2,3})?$", RegexOptions.IgnoreCase)]
    private static partial Regex CcByPattern();

    [GeneratedRegex(@"^(CC0|CC[ -]ZERO)([ -]1\.0)?( Universal)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Cc0Pattern();

    [GeneratedRegex(@"^(public domain|PD|PDM)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PublicDomainPattern();

    public static bool IsFree(string? licenseShortName)
    {
        if (string.IsNullOrWhiteSpace(licenseShortName)) return false;
        var name = licenseShortName.Trim();
        if (Regex.IsMatch(name, @"\b(NC|ND)\b", RegexOptions.IgnoreCase)) return false;
        return CcByPattern().IsMatch(name) || Cc0Pattern().IsMatch(name) || PublicDomainPattern().IsMatch(name);
    }

    /// <summary>Public domain and CC0 files may legitimately have no named author.</summary>
    public static bool AuthorOptional(string? licenseShortName)
    {
        if (string.IsNullOrWhiteSpace(licenseShortName)) return false;
        var name = licenseShortName.Trim();
        return Cc0Pattern().IsMatch(name) || PublicDomainPattern().IsMatch(name);
    }
}
