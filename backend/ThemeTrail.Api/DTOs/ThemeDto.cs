namespace ThemeTrail.Api.DTOs;

public record ThemeDto(
    int Id,
    string Slug,
    string Name,
    string? Description,
    string? Icon,
    string ContentLocale = "ru"
);