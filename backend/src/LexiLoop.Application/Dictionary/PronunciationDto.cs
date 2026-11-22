namespace LexiLoop.Application.Dictionary;

public sealed record PronunciationDto(
    Guid Id,
    Guid? WordFormId,
    string Text,
    string NormalizedText,
    string? Ipa,
    string? Accent,
    string? Region,
    string? AudioUrl,
    string? AudioFormat,
    string? FeaturesJson);
