using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryCorrectionReviewRevision : BaseEntity
{
    private DictionaryCorrectionReviewRevision()
    {
        PatchContractVersion = BaseSnapshot = PatchPayload = ActorId = string.Empty;
    }

    public DictionaryCorrectionReviewRevision(Guid proposalId, Guid observationRevisionId, int revisionNumber,
        string baseSnapshot, string patchPayload, DictionaryCorrectionReviewerKind actorKind, string actorId, DateTime nowUtc)
    {
        ProposalId = DomainGuard.RequireId(proposalId, nameof(proposalId));
        ObservationRevisionId = DomainGuard.RequireId(observationRevisionId, nameof(observationRevisionId));
        if (revisionNumber is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(revisionNumber));
        RevisionNumber = revisionNumber;
        PatchContractVersion = "lexiloop-correction-review-v1";
        BaseSnapshot = DictionaryCorrectionValue.JsonObject(baseSnapshot, 131072);
        PatchPayload = DictionaryCorrectionValue.JsonObject(patchPayload, 65536);
        DictionaryCorrectionReviewEvent.ValidateActor(actorKind, actorId, false);
        ActorKind = actorKind;
        ActorId = actorId;
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }

    public Guid ProposalId { get; private set; }
    public Guid ObservationRevisionId { get; private set; }
    public int RevisionNumber { get; private set; }
    public string PatchContractVersion { get; private set; }
    public string BaseSnapshot { get; private set; }
    public string PatchPayload { get; private set; }
    public DictionaryCorrectionReviewerKind ActorKind { get; private set; }
    public string ActorId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
}
