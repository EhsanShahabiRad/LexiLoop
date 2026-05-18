namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLookupResultDto(
    Guid WordId,
    string Text,
    string NormalizedText,
    string SourceLanguage,
    string TargetLanguage,
    bool IsCached,
    IReadOnlyList<MeaningDto> Meanings,
    IReadOnlyList<WordFormDto> WordForms,
    GrammarProfileDto? GrammarProfile);
