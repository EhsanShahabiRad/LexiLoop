namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLexemeDto(
    Guid Id,
    Guid? PartOfSpeechId,
    string? PartOfSpeechCode,
    string? PartOfSpeechName,
    string EntryKind,
    string? LexemeKey,
    string? CoverageStatus,
    int DisplayOrder,
    IReadOnlyList<WordSenseDto> Senses,
    IReadOnlyList<WordFormDto> Forms,
    IReadOnlyList<GrammarProfileDto> GrammarProfiles,
    IReadOnlyList<PronunciationDto> Pronunciations,
    IReadOnlyList<ExampleSentenceDto> Examples);
