namespace LexiLoop.Application.Dictionary;

public sealed record TranslationResult(
    string TranslatedText,
    string Provider,
    string? ProviderReference = null);
