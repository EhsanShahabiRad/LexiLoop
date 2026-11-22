namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLexemeMatchDto(
    string MatchType,
    string MatchedText,
    IReadOnlyList<Guid> MatchedFormIds,
    DictionaryWordDto Word,
    DictionaryLexemeDto Lexeme);
