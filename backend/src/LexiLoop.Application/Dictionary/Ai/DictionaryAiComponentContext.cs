namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiComponentContext(
    string LexemeRef,
    string Lemma,
    string PartOfSpeechCode,
    string EntryKind,
    IReadOnlyList<DictionaryAiComponentSense> Senses);

public sealed record DictionaryAiComponentSense(
    string Reference,
    string? DefinitionText,
    string? DefinitionLanguage,
    string? UsageNote,
    string? RegisterLabel,
    string? DomainLabel);

public sealed record DictionaryAiComponentLimits(
    int MaxTextLength,
    int MaxSenses,
    int MaxForms,
    int MaxProfiles,
    int MaxParadigmSlots,
    int MaxAlternatives,
    int MaxComplements,
    int MaxRelationsPerAssessment,
    int MaxResponseLength);
