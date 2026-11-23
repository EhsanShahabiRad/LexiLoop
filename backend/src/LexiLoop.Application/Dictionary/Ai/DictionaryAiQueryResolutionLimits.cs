namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiQueryResolutionLimits(
    int MaxQueryLength,
    int MaxLemmaLength,
    int MaxCandidates,
    int MaxResponseLength);
