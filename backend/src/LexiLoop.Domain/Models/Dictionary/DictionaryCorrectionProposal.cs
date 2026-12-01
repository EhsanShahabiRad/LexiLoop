using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class DictionaryCorrectionProposal : AggregateRoot
{
    private readonly List<DictionaryCorrectionProposalRevision> revisions = [];
    private readonly List<DictionaryCorrectionReviewEvent> reviewEvents = [];

    private DictionaryCorrectionProposal()
    {
        CaptureContractVersion = string.Empty;
        BaseSnapshot = string.Empty;
    }

    public DictionaryCorrectionProposal(Guid wordLexemeId, Guid referenceLanguageId,
        DictionaryCorrectionOperationKind operationKind, string baseSnapshot, DateTime nowUtc)
    {
        if (!Enum.IsDefined(operationKind)) throw new ArgumentOutOfRangeException(nameof(operationKind));
        WordLexemeId = DomainGuard.RequireId(wordLexemeId, nameof(wordLexemeId));
        ReferenceLanguageId = DomainGuard.RequireId(referenceLanguageId, nameof(referenceLanguageId));
        OperationKind = operationKind;
        Status = DictionaryCorrectionStatus.Pending;
        CaptureContractVersion = "lexiloop-correction-capture-v1";
        BaseSnapshot = DictionaryCorrectionValue.JsonObject(baseSnapshot, 131072);
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }
    public Guid ReferenceLanguageId { get; private set; }
    public DictionaryCorrectionOperationKind OperationKind { get; private set; }
    public DictionaryCorrectionStatus Status { get; private set; }
    public string CaptureContractVersion { get; private set; }
    public string BaseSnapshot { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? StaleAtUtc { get; private set; }
    public DictionaryCorrectionStaleReason? StaleReasonCode { get; private set; }
    public IReadOnlyCollection<DictionaryCorrectionProposalRevision> Revisions => revisions.AsReadOnly();
    public int ReviewVersion { get; private set; } = 1;
    public Guid? SelectedReviewRevisionId { get; private set; }
    public IReadOnlyCollection<DictionaryCorrectionReviewEvent> ReviewEvents => reviewEvents.AsReadOnly();

    public DictionaryCorrectionReviewEvent Decide(Guid commandId, DictionaryCorrectionReviewAction action,
        int expectedVersion, Guid? draftId, DictionaryCorrectionReviewerKind actorKind, string actorId,
        string? reason, string? audit, DateTime nowUtc)
    {
        if (ReviewVersion != expectedVersion || nowUtc < UpdatedAtUtc
            || Status is DictionaryCorrectionStatus.Denied or DictionaryCorrectionStatus.Applied or DictionaryCorrectionStatus.Stale)
            throw new InvalidOperationException("The review version or state changed.");
        var next = action switch
        {
            DictionaryCorrectionReviewAction.Edited => DictionaryCorrectionStatus.Pending,
            DictionaryCorrectionReviewAction.Approved when Status == DictionaryCorrectionStatus.Pending
                => DictionaryCorrectionStatus.Approved,
            DictionaryCorrectionReviewAction.Denied => DictionaryCorrectionStatus.Denied,
            DictionaryCorrectionReviewAction.Applied when Status == DictionaryCorrectionStatus.Approved
                && draftId == SelectedReviewRevisionId => DictionaryCorrectionStatus.Applied,
            _ => throw new InvalidOperationException("The decision is not allowed.")
        };
        var decision = new DictionaryCorrectionReviewEvent(Id, draftId, commandId, action, expectedVersion,
            actorKind, actorId, reason, audit, nowUtc);
        reviewEvents.Add(decision);
        if (action != DictionaryCorrectionReviewAction.Denied) SelectedReviewRevisionId = draftId;
        Status = next;
        ReviewVersion++;
        UpdatedAtUtc = nowUtc;
        return decision;
    }

    public DictionaryCorrectionProposalRevision AddObservation(Guid captureId, Guid workItemId, string payload,
        string providerId, string configuredModel, string? returnedModel, string promptVersion,
        string providerSchemaVersion, string profileVersion, string limitsVersion, DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (Status != DictionaryCorrectionStatus.Pending || revisions.Count >= 4 || nowUtc < UpdatedAtUtc
            || revisions.Any(item => item.CaptureId == captureId)
            || !revisions.OrderBy(item => item.RevisionNumber).Select(item => item.RevisionNumber)
                .SequenceEqual(Enumerable.Range(1, revisions.Count)))
            throw new InvalidOperationException("A current bounded pending observation is required.");
        var revision = new DictionaryCorrectionProposalRevision(this, revisions.Count + 1, captureId, workItemId,
            payload, providerId, configuredModel, returnedModel, promptVersion, providerSchemaVersion,
            profileVersion, limitsVersion, nowUtc);
        revisions.Add(revision);
        UpdatedAtUtc = nowUtc;
        return revision;
    }

    public void MarkStale(DictionaryCorrectionStaleReason reason, DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));
        if (nowUtc < UpdatedAtUtc) throw new ArgumentOutOfRangeException(nameof(nowUtc));
        if (Status is DictionaryCorrectionStatus.Stale or DictionaryCorrectionStatus.Denied or DictionaryCorrectionStatus.Applied) return;
        var decision = new DictionaryCorrectionReviewEvent(Id, SelectedReviewRevisionId, Guid.NewGuid(),
            DictionaryCorrectionReviewAction.Stale, ReviewVersion, DictionaryCorrectionReviewerKind.System,
            "lexiloop-correction-store", reason.ToString(), null, nowUtc);
        reviewEvents.Add(decision);
        ReviewVersion++;
        Status = DictionaryCorrectionStatus.Stale;
        StaleReasonCode = reason;
        StaleAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }
}
