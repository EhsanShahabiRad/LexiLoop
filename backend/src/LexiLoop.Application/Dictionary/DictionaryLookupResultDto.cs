namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLookupResultDto(
    DictionaryWordDto? Word,
    string SourceLanguage,
    string TargetLanguage,
    bool IsCached,
    bool Found,
    IReadOnlyList<WordSenseDto> Senses);
