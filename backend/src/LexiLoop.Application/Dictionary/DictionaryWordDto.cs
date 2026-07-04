namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryWordDto(
    Guid Id,
    string Text,
    string NormalizedText,
    string LanguageCode,
    string EntryKind);
