namespace LexiLoop.Application.Dictionary;

public sealed record WordSenseDto(
    Guid Id,
    Guid? PartOfSpeechId,
    string? PartOfSpeechCode,
    string? PartOfSpeechName,
    string? DefinitionText,
    string? UsageNote,
    string? RegisterLabel,
    string? DomainLabel,
    int DisplayOrder,
    IReadOnlyList<SenseTranslationDto> Translations,
    IReadOnlyList<ExampleSentenceDto> Examples,
    IReadOnlyList<WordFormDto> Forms,
    IReadOnlyList<GrammarProfileDto> GrammarProfiles,
    IReadOnlyList<PronunciationDto> Pronunciations);
