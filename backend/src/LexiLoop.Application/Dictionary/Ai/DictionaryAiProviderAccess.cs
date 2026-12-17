namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiWorkScope(
    string Stage,
    string SchemaVersion,
    string CompletenessProfileVersion,
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string? LexemeRef)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FocusKey { get; init; }
}

public sealed record DictionaryAiWorkPermit(
    Guid WorkItemId,
    Guid LeaseToken,
    DateTime LeaseExpiresAtUtc,
    DateTime DeadlineUtc);

public interface IDictionaryAiWorkAuthorizer
{
    ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(
        DictionaryAiWorkScope scope,
        CancellationToken cancellationToken = default);
}

public sealed record DictionaryAiProviderUsage(
    Guid WorkItemId,
    string Stage,
    string Model,
    string PromptVersion,
    string SchemaVersion,
    string CompletenessProfileVersion,
    string LimitsVersion,
    string? LexemeRef,
    int Attempt,
    int? InputTokens,
    int? OutputTokens,
    int? ReasoningTokens,
    decimal ReservedUsd,
    decimal? SettledUsd,
    bool IsSettled)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DictionaryAiCacheUsage? CacheUsage { get; init; }
}

public interface IDictionaryAiProviderSession
{
    IReadOnlyList<DictionaryAiProviderUsage> Usage { get; }
}

public sealed class DictionaryAiProviderException : Exception
{
    public DictionaryCoverageFailureDetails? FailureDetails { get; init; }

    public DictionaryAiProviderException(string reasonCode)
        : base("Dictionary AI work could not be completed safely.")
    {
        if (string.IsNullOrEmpty(reasonCode) || reasonCode.Length > 64
            || reasonCode.Any(character => character is not (>= 'a' and <= 'z') and not '_'))
        {
            throw new ArgumentException("A bounded safe failure code is required.", nameof(reasonCode));
        }

        ReasonCode = reasonCode;
    }

    public string ReasonCode { get; }
}
