namespace LexiLoop.Application.Dictionary;

public sealed record MeaningDto(
    Guid Id,
    string MeaningText,
    string NormalizedMeaning,
    Guid PartOfSpeechId,
    string PartOfSpeechCode,
    string PartOfSpeechName,
    string? UsageNote,
    string? SourceProvider,
    string? ProviderReference,
    IReadOnlyList<ExampleSentenceDto> ExampleSentences);
