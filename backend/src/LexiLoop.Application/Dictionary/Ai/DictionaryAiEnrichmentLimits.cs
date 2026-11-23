namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiEnrichmentLimits(
    int MaxTextLength,
    int MaxSenses,
    int MaxTranslationsPerSense,
    int MaxForms,
    int MaxResponseLength);
