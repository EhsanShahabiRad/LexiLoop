using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryOperation : BaseEntity
{
    private DictionaryQueryOperation() { }

    public DictionaryQueryOperation(string queryText, Guid queryLanguageId, Guid learningLanguageId,
        Guid referenceLanguageId, Guid allocationId, string contextJson, DateTime requestedAtUtc, DateTime createdAtUtc)
    {
        NormalizedQueryText = DictionaryQueryValue.Identity(queryText);
        QueryLanguageId = DomainGuard.RequireId(queryLanguageId, nameof(queryLanguageId));
        LearningLanguageId = DomainGuard.RequireId(learningLanguageId, nameof(learningLanguageId));
        ReferenceLanguageId = DomainGuard.RequireId(referenceLanguageId, nameof(referenceLanguageId));
        if (learningLanguageId == referenceLanguageId
            || queryLanguageId != learningLanguageId && queryLanguageId != referenceLanguageId)
            throw new ArgumentException("A directed query language is required.");
        AllocationId = DomainGuard.RequireId(allocationId, nameof(allocationId));
        ProfileVersion = "de-verb-v1";
        ContractVersion = "lexiloop-query-operation-v3";
        LimitsVersion = DictionaryQueryCapacity.LimitsVersion;
        ContextJson = DictionaryQueryValue.JsonObject(contextJson, 131072);
        RequestedAtUtc = DomainGuard.RequireUtc(requestedAtUtc, nameof(requestedAtUtc));
        CreatedAtUtc = DomainGuard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
        if (createdAtUtc < requestedAtUtc || createdAtUtc >= requestedAtUtc.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds))
            throw new ArgumentOutOfRangeException(nameof(createdAtUtc));
        UpdatedAtUtc = createdAtUtc;
        ExpiresAtUtc = requestedAtUtc.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds);
        ExecutionState = DictionaryQueryExecutionState.Queued;
        DiscoveryState = DictionaryQueryDiscoveryState.Pending;
        NextPageNumber = 1;
    }

    public void SkipDiscovery(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (DiscoveryState != DictionaryQueryDiscoveryState.Pending || NextPageNumber != 1)
            throw new InvalidOperationException("Only an unstarted discovery intent can be skipped.");
        DiscoveryState = DictionaryQueryDiscoveryState.NotRequested;
        UpdatedAtUtc = nowUtc;
    }

    public void Start(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        ExecutionState = DictionaryQueryExecutionState.Running;
        UpdatedAtUtc = nowUtc;
    }

    public void AdvanceContext(string contextJson, DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        ContextJson = DictionaryQueryValue.JsonObject(contextJson, 131072);
        UpdatedAtUtc = nowUtc;
    }

    public void BeginDiscovery(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (DiscoveryState is not (DictionaryQueryDiscoveryState.Pending or DictionaryQueryDiscoveryState.Running))
            throw new InvalidOperationException("Discovery is not pending.");
        DiscoveryState = DictionaryQueryDiscoveryState.Running;
        UpdatedAtUtc = nowUtc;
    }

    public void AcceptPage(int pageNumber, bool exhausted, int candidateCount, DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (DiscoveryState is not (DictionaryQueryDiscoveryState.Pending or DictionaryQueryDiscoveryState.Running)
            || pageNumber != NextPageNumber || pageNumber is < 1 or > DictionaryQueryCapacity.MaximumPages
            || candidateCount is < 0 or > DictionaryQueryCapacity.MaximumCandidates)
            throw new InvalidOperationException("The next bounded page is required.");
        NextPageNumber++;
        if (exhausted)
        {
            DiscoveryState = DictionaryQueryDiscoveryState.Exhausted;
            DiscoveryCompletedAtUtc = nowUtc;
        }
        else if (pageNumber == DictionaryQueryCapacity.MaximumPages || candidateCount == DictionaryQueryCapacity.MaximumCandidates)
        {
            DiscoveryState = DictionaryQueryDiscoveryState.Limited;
            LastFailureCode = candidateCount == DictionaryQueryCapacity.MaximumCandidates ? "candidate_limit" : "page_limit";
        }
        else DiscoveryState = DictionaryQueryDiscoveryState.Pending;
        UpdatedAtUtc = nowUtc;
    }

    public (int Ordinal, long Revision) PublishMember(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (LastResultOrdinal >= 4096) throw new InvalidOperationException("Membership capacity is exhausted.");
        LastResultOrdinal++;
        ResultRevision = checked(ResultRevision + 1);
        FirstUsableAtUtc ??= nowUtc;
        UpdatedAtUtc = nowUtc;
        return (LastResultOrdinal, ResultRevision);
    }

    public void MarkCoreReady(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (CoreCompletedAtUtc.HasValue) return;
        if (DiscoveryState != DictionaryQueryDiscoveryState.Exhausted
            || DiscoveryCompletedAtUtc is null || FirstUsableAtUtc is null || LastFailureCode is not null)
            throw new InvalidOperationException("Exhausted usable unblocked core is required.");
        CoreCompletedAtUtc ??= nowUtc;
        NextDiscoveryReviewAtUtc = nowUtc.AddMonths(6);
        UpdatedAtUtc = nowUtc;
    }

    public void MarkCompactCoreReady(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (DiscoveryState != DictionaryQueryDiscoveryState.Exhausted || FirstUsableAtUtc is null || LastFailureCode is not null)
            throw new InvalidOperationException("Exhausted usable compact core is required.");
        CoreCompletedAtUtc ??= nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void RequestOptional(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (LimitsVersion != DictionaryQueryCapacity.LimitsVersion
            || nowUtc < UpdatedAtUtc || nowUtc >= ExpiresAtUtc || CoreCompletedAtUtc is null
            || OptionalRequestedAtUtc is not null || LastFailureCode is not null
            || ExecutionState == DictionaryQueryExecutionState.Suspended)
            throw new InvalidOperationException("One current optional request is permitted.");
        OptionalRequestedAtUtc = nowUtc;
        OptionalDeadlineAtUtc = nowUtc.AddSeconds(DictionaryQueryCapacity.OptionalBundleSeconds) < ExpiresAtUtc
            ? nowUtc.AddSeconds(DictionaryQueryCapacity.OptionalBundleSeconds) : ExpiresAtUtc;
        ClosedAtUtc = null;
        ExecutionState = DictionaryQueryExecutionState.Running;
        UpdatedAtUtc = nowUtc;
    }

    public void RequestFocusedOptional(DateTime nowUtc, bool allowPartialCoreReview = false)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (LimitsVersion != DictionaryQueryCapacity.LimitsVersion || nowUtc < UpdatedAtUtc
            || nowUtc >= ExpiresAtUtc || FirstUsableAtUtc is null
            || LastFailureCode is not null && !(allowPartialCoreReview && LastFailureCode == "pending_review")
            || ExecutionState == DictionaryQueryExecutionState.Suspended
            || OptionalDeadlineAtUtc <= nowUtc)
            throw new InvalidOperationException("A live usable query with remaining allowance is required.");
        OptionalRequestedAtUtc ??= nowUtc;
        OptionalDeadlineAtUtc ??= nowUtc.AddSeconds(DictionaryQueryCapacity.OptionalBundleSeconds) < ExpiresAtUtc
            ? nowUtc.AddSeconds(DictionaryQueryCapacity.OptionalBundleSeconds) : ExpiresAtUtc;
        OptionalCompletedAtUtc = null;
        ClosedAtUtc = null;
        ExecutionState = DictionaryQueryExecutionState.Running;
        UpdatedAtUtc = nowUtc;
    }

    public void ContinueExplicitly(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (LimitsVersion != DictionaryQueryCapacity.LimitsVersion || nowUtc < UpdatedAtUtc
            || nowUtc >= ExpiresAtUtc || LastFailureCode is not null
            || DiscoveryState != DictionaryQueryDiscoveryState.Pending
            || ExecutionState != DictionaryQueryExecutionState.Closed)
            throw new InvalidOperationException("A live explicit continuation is required.");
        ClosedAtUtc = null;
        ExecutionState = DictionaryQueryExecutionState.Queued;
        UpdatedAtUtc = nowUtc;
    }

    public void CompleteOptional(DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (OptionalRequestedAtUtc is null || OptionalDeadlineAtUtc is null || nowUtc > OptionalDeadlineAtUtc)
            throw new InvalidOperationException("The optional bundle has no live deadline.");
        OptionalCompletedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void StopDiscovery(DictionaryQueryDiscoveryState state, string reason, DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        if (state is not (DictionaryQueryDiscoveryState.Uncertain or DictionaryQueryDiscoveryState.Limited
            or DictionaryQueryDiscoveryState.Failed or DictionaryQueryDiscoveryState.Blocked))
            throw new ArgumentOutOfRangeException(nameof(state));
        DiscoveryState = state;
        LastFailureCode = DictionaryQueryValue.Reason(reason);
        NextDiscoveryReviewAtUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    public void RecordFailure(string reason, DateTime nowUtc)
    {
        EnsureOpen(nowUtc);
        LastFailureCode = DictionaryQueryValue.Reason(reason);
        NextDiscoveryReviewAtUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    public void IsolateUnknownCostFailure(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (ExecutionState != DictionaryQueryExecutionState.Suspended || LastFailureCode != "unknown_billing"
            || ClosedAtUtc is null || nowUtc < UpdatedAtUtc)
            throw new InvalidOperationException("Only a retained unknown-cost suspension can be isolated.");
        ExecutionState = DictionaryQueryExecutionState.Closed;
        UpdatedAtUtc = nowUtc;
    }

    public void Close(DateTime nowUtc, string? reason = null, bool suspended = false)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (nowUtc < UpdatedAtUtc) throw new ArgumentOutOfRangeException(nameof(nowUtc));
        ExecutionState = suspended ? DictionaryQueryExecutionState.Suspended : DictionaryQueryExecutionState.Closed;
        LastFailureCode = DictionaryQueryValue.Reason(reason) ?? LastFailureCode;
        if (LastFailureCode is not null) NextDiscoveryReviewAtUtc = null;
        ClosedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureOpen(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (LimitsVersion != DictionaryQueryCapacity.LimitsVersion
            || nowUtc < UpdatedAtUtc || nowUtc >= ExpiresAtUtc
            || ExecutionState is DictionaryQueryExecutionState.Closed or DictionaryQueryExecutionState.Suspended)
            throw new InvalidOperationException("A current open operation is required.");
    }

    public string NormalizedQueryText { get; private set; } = string.Empty;
    public Guid QueryLanguageId { get; private set; }
    public Guid LearningLanguageId { get; private set; }
    public Guid ReferenceLanguageId { get; private set; }
    public string ProfileVersion { get; private set; } = string.Empty;
    public string ContractVersion { get; private set; } = string.Empty;
    public string LimitsVersion { get; private set; } = string.Empty;
    public Guid AllocationId { get; private set; }
    public DictionaryQueryExecutionState ExecutionState { get; private set; }
    public DictionaryQueryDiscoveryState DiscoveryState { get; private set; }
    public string? LastFailureCode { get; private set; }
    public int NextPageNumber { get; private set; }
    public long ResultRevision { get; private set; }
    public int LastResultOrdinal { get; private set; }
    public string ContextJson { get; private set; } = string.Empty;
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? FirstUsableAtUtc { get; private set; }
    public DateTime? DiscoveryCompletedAtUtc { get; private set; }
    public DateTime? CoreCompletedAtUtc { get; private set; }
    public DateTime? NextDiscoveryReviewAtUtc { get; private set; }
    public DateTime? OptionalRequestedAtUtc { get; private set; }
    public DateTime? OptionalDeadlineAtUtc { get; private set; }
    public DateTime? OptionalCompletedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
}
