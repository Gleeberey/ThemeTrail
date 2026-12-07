namespace ThemeTrail.Api.DTOs;

/// <summary>
/// Author, license and source page of a Wikimedia Commons image. Clients must display it next to the
/// image (CC BY and CC BY-SA require attribution); see docs/data-pipeline.md.
/// </summary>
/// <param name="Author">Author as stated on Commons; null for public domain files without a named author.</param>
/// <param name="License">License short name, for example "CC BY-SA 4.0".</param>
/// <param name="LicenseUrl">Link to the license text; null for public domain.</param>
/// <param name="SourceUrl">Commons description page of the file.</param>
public record ImageAttributionDto(
    string? Author,
    string License,
    string? LicenseUrl,
    string SourceUrl
);
