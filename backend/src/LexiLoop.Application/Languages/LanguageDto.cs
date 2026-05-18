namespace LexiLoop.Application.Languages;

public sealed record LanguageDto(
    Guid Id,
    string Code,
    string Name,
    string? NativeName,
    int SortOrder);
