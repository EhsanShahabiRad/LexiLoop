namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiCacheUsage(int CachedInputTokens = 0, int CacheWrite30mTokens = 0)
{
    public static DictionaryAiCacheUsage None { get; } = new();
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => CachedInputTokens == 0 && CacheWrite30mTokens == 0;

    public void Validate(int inputTokens)
    {
        if (inputTokens <= 0 || CachedInputTokens < 0 || CacheWrite30mTokens < 0
            || (long)CachedInputTokens + CacheWrite30mTokens > inputTokens)
            throw new DictionaryAiProviderException("usage_mismatch");
    }
}

public sealed record DictionaryAiTokenBillingReceipt(Guid AttemptId, int AttemptNumber,
    int InputTokens, int OutputTokens, int ReasoningTokens, int CachedInputTokens,
    int CacheWrite30mTokens, decimal ActualUsd)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public DictionaryAiCacheUsage Cache => new(CachedInputTokens, CacheWrite30mTokens);
}
