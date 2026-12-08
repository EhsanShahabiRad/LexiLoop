using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryPage : BaseEntity
{
    private DictionaryQueryPage() { }

    public DictionaryQueryPage(Guid operationId, int pageNumber, DateTime createdAtUtc, string pageKind = "discovery")
    {
        OperationId = DomainGuard.RequireId(operationId, nameof(operationId));
        if (pageNumber is < 1 or > DictionaryQueryCapacity.MaximumPages) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        if (pageKind is not ("discovery" or "verb_core")) throw new ArgumentException("Unknown page kind.", nameof(pageKind));
        PageKind = pageKind;
        PageNumber = pageNumber;
        PageReference = "page_" + pageNumber;
        State = DictionaryQueryPageState.Pending;
        CreatedAtUtc = DomainGuard.RequireUtc(createdAtUtc, nameof(createdAtUtc));
    }

    public void Start()
    {
        if (State != DictionaryQueryPageState.Pending) throw new InvalidOperationException("A pending page is required.");
        State = DictionaryQueryPageState.Running;
    }

    public void Commit(bool exhausted, int candidateCount, int duplicateCount, Guid? providerSourceId, DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (State is not (DictionaryQueryPageState.Pending or DictionaryQueryPageState.Running)
            || candidateCount < 0 || duplicateCount < 0 || candidateCount + duplicateCount > 4
            || PageKind == "discovery" && (!exhausted && (candidateCount != 4 || duplicateCount != 0)
                || candidateCount == 0 && duplicateCount != 0)
            || PageKind == "verb_core" && !exhausted && candidateCount + duplicateCount == 0 || nowUtc < CreatedAtUtc)
            throw new InvalidOperationException("A validated advancing page is required.");
        if (providerSourceId.HasValue) DomainGuard.RequireId(providerSourceId.Value, nameof(providerSourceId));
        CandidateCount = candidateCount;
        DuplicateCount = duplicateCount;
        ProviderSourceId = providerSourceId;
        Continuation = exhausted ? "exhausted" : "more";
        CommittedAtUtc = nowUtc;
        State = DictionaryQueryPageState.Committed;
    }

    public void Fail(string reason)
    {
        if (State == DictionaryQueryPageState.Committed) throw new InvalidOperationException("Committed pages are immutable.");
        State = DictionaryQueryPageState.Failed;
        LastFailureCode = DictionaryQueryValue.Reason(reason);
    }

    public Guid OperationId { get; private set; }
    public int PageNumber { get; private set; }
    public string PageKind { get; private set; } = "discovery";
    public string PageReference { get; private set; } = string.Empty;
    public DictionaryQueryPageState State { get; private set; }
    public string? Continuation { get; private set; }
    public int CandidateCount { get; private set; }
    public int DuplicateCount { get; private set; }
    public Guid? ProviderSourceId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CommittedAtUtc { get; private set; }
    public string? LastFailureCode { get; private set; }
}
