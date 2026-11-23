namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiEnrichmentContext(
    string LexemeRef,
    string Lemma,
    string PartOfSpeechCode,
    string EntryKind,
    IReadOnlyList<DictionaryAiSenseContext> Senses);

public sealed record DictionaryAiSenseContext(
    string Reference,
    string? DefinitionText,
    string? DefinitionLanguage,
    string? UsageNote,
    string? RegisterLabel,
    string? DomainLabel,
    IReadOnlyList<DictionaryAiTranslationContext> Translations);

public sealed record DictionaryAiTranslationContext(
    string Reference,
    string TranslationText,
    string TranslationLanguage,
    string? UsageNote,
    string? RegisterLabel);
