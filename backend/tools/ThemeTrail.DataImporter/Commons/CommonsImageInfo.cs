namespace ThemeTrail.DataImporter.Commons;

public sealed record CommonsImageInfo(
    string FileName,
    string? ThumbnailUrl,
    string? OriginalUrl,
    string? DescriptionUrl,
    string? Author,
    string? LicenseShortName,
    string? LicenseUrl);
