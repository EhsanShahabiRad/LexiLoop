namespace LexiLoop.Application.Dictionary;

public sealed record ExampleSentenceDto(
    Guid Id,
    Guid? SenseId,
    Guid? SenseTranslationId,
    string SourceSentence,
    string NormalizedSourceSentence,
    string? TranslatedSentence,
    string? NormalizedTranslatedSentence,
    string? DifficultyLevel,
    string? Note,
    int DisplayOrder);
