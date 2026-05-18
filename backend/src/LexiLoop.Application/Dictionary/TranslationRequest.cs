namespace LexiLoop.Application.Dictionary;

public sealed record TranslationRequest(
    string SourceLanguage,
    string TargetLanguage,
    string Text);
