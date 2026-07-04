namespace LexiLoop.Application.Dictionary;

public sealed record DictionaryLookupRequest(
    string SourceLanguage,
    string TargetLanguage,
    string Text,
    Guid? LanguagePairId = null);
