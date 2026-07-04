namespace LexiLoop.Application.Dictionary;

public sealed record SenseTranslationDto(
    Guid Id,
    string TargetLanguageCode,
    string TranslationText,
    string NormalizedTranslationText,
    string? UsageNote,
    string? RegisterLabel,
    decimal? Confidence,
    int DisplayOrder,
    bool IsSaved);
