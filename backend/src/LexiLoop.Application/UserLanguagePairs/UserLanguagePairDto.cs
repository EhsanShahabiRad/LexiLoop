using LexiLoop.Application.Languages;

namespace LexiLoop.Application.UserLanguagePairs;

public sealed record UserLanguagePairDto(
    Guid Id,
    LanguageDto SourceLanguage,
    LanguageDto TargetLanguage,
    DateTime CreatedAtUtc)
{
    public bool IsPreferred { get; init; }
}
