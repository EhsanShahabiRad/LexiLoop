namespace LexiLoop.Application.Dictionary;

public sealed record ExampleSentenceDto(
    Guid Id,
    string SourceSentence,
    string TranslatedSentence,
    string? DifficultyLevel,
    string? Note,
    string? SourceProvider,
    string? ProviderReference,
    int SortOrder);
