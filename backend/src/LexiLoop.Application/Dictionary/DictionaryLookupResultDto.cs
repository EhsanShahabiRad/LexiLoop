namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLookupResultDto(
    string QueryText,
    string SourceLanguage,
    string TargetLanguage,
    bool IsCached,
    bool Found,
    IReadOnlyList<DictionaryLexemeMatchDto> Matches);
