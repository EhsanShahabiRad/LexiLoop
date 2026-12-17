namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryQueryRuntimePolicy(bool Enabled = false, bool EnforceCostLimits = true);

public interface IDictionaryQueryAllocation
{
    Guid AllocationId { get; }
    bool IsActive { get; }
    bool IsOperator { get; }
    bool CanResumeAfterRestart => false;
    void Stop();
}

public sealed record DictionaryQueryBudget(
    decimal ReservedUsd, decimal SettledUsd, decimal UnknownReservedUsd,
    decimal? RemainingQueryUsd, bool AllocationStopped);

public sealed record DictionaryQueryProgress(
    Guid OperationId, string ContractVersion, string NormalizedQueryText,
    string QueryLanguage, string LearningLanguage, string ReferenceLanguage, string ProfileVersion,
    string ExecutionState, string DiscoveryState, string SupportedCoreState,
    long ResultRevision, int MembershipCount, int AvailableMatchCount,
    int DiscoveredCandidateCount, int SupportedCandidateCount, int UnsupportedCandidateCount,
    int PendingCandidateCount, int BlockedCandidateCount, int FailedCandidateCount,
    DateTime RequestedAtUtc, DateTime CreatedAtUtc, DateTime ExpiresAtUtc,
    DateTime? FirstUsableAtUtc, DateTime? DiscoveryCompletedAtUtc, DateTime? CoreCompletedAtUtc,
    DateTime? OptionalRequestedAtUtc, DateTime? OptionalDeadlineAtUtc, DateTime? OptionalCompletedAtUtc,
    string? SafeReasonCode, DictionaryQueryBudget Budget, bool HasNewerResults)
{
    public int NextPageNumber { get; init; }
    public bool IsCorePending { get; init; }
}

public sealed record DictionaryQueryStartResult(
    string ContractVersion, string Admission, Guid? OperationId,
    IReadOnlyList<DictionaryResolutionMatchDto> Matches, DictionaryQueryProgress? Progress, string? ReasonCode);

public sealed record DictionaryQueryResultCursor(
    Guid OperationId, long MembershipWatermark, int AfterOrdinal, int PageSize = 16);

public sealed record DictionaryQueryReadResult(
    string Status, DictionaryQueryProgress? Progress, IReadOnlyList<DictionaryResolutionMatchDto> Matches,
    long? MembershipWatermark, DictionaryQueryResultCursor? NextCursor, string? ReasonCode);

public interface IDictionaryQueryOperations
{
    bool Enabled { get; }
    Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request,
        DateTime requestedAtUtc, CancellationToken cancellationToken);
    Task<DictionaryQueryReadResult> ReadAsync(Guid operationId,
        DictionaryQueryResultCursor? cursor, CancellationToken cancellationToken);
    Task RequestOptionalAsync(Guid operationId, IReadOnlyList<string> stages, CancellationToken cancellationToken);
    Task CancelAsync(Guid operationId, CancellationToken cancellationToken);
}

public interface IDictionaryQueryProcessor
{
    bool Enabled { get; }
    Task<bool> ProcessNextAsync(CancellationToken cancellationToken);
}

public interface IDictionaryQueryOperationStore : IDictionaryQueryOperations
{
    Task<DictionaryAiStageWork?> AcquireQueryJobAsync(CancellationToken cancellationToken);
    Task CommitQueryJobAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken);
    Task FinishQueryJobAsync(DictionaryAiStageWork work, string? failure, CancellationToken cancellationToken);
}

public interface IDictionaryQueryWorkJournal
{
    bool RequiresQueryWork { get; }
    bool OwnsQueryWork(DictionaryAiWorkScope scope);
    Task<Guid> PrepareCountAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken token);
    Task SettleCountAsync(Guid attemptId, int inputTokens, CancellationToken token);
    Task<Guid> PrepareGenerationAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit,
        Guid countAttemptId, int inputTokens, int maximumOutputTokens, CancellationToken token);
    Task<IDisposable> DispatchAsync(Guid attemptId, CancellationToken token);
    Task SettleGenerationAsync(Guid attemptId, int inputTokens, int outputTokens,
        int reasoningTokens, decimal actualUsd, CancellationToken token);
    Task SettleGenerationWithCacheAsync(Guid attemptId, int inputTokens, int outputTokens,
        int reasoningTokens, decimal actualUsd, DictionaryAiCacheUsage cache, CancellationToken token)
    {
        cache.Validate(inputTokens);
        if (!cache.IsEmpty) throw new DictionaryAiProviderException("usage_mismatch");
        return SettleGenerationAsync(attemptId, inputTokens, outputTokens, reasoningTokens, actualUsd, token);
    }
    Task UnknownAsync(Guid attemptId, CancellationToken token);
}

public interface IDictionaryQueryObservers
{
    IDisposable? TryObserve();
}
