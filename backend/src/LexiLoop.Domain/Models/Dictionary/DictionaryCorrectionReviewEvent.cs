using System.Text.RegularExpressions;
using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryCorrectionReviewEvent : BaseEntity
{
    private DictionaryCorrectionReviewEvent() { ActorId = string.Empty; }

    public DictionaryCorrectionReviewEvent(Guid proposalId, Guid? reviewRevisionId, Guid commandId,
        DictionaryCorrectionReviewAction action, int expectedVersion, DictionaryCorrectionReviewerKind actorKind,
        string actorId, string? reason, string? appliedAudit, DateTime nowUtc)
    {
        ProposalId = DomainGuard.RequireId(proposalId, nameof(proposalId));
        if (reviewRevisionId.HasValue) DomainGuard.RequireId(reviewRevisionId.Value, nameof(reviewRevisionId));
        ReviewRevisionId = reviewRevisionId;
        CommandId = DomainGuard.RequireId(commandId, nameof(commandId));
        if (!Enum.IsDefined(action) || expectedVersion is < 1 or > 64) throw new ArgumentException("Invalid review event.");
        if (action is DictionaryCorrectionReviewAction.Edited or DictionaryCorrectionReviewAction.Approved
            or DictionaryCorrectionReviewAction.Applied && reviewRevisionId is null)
            throw new ArgumentException("An exact review draft is required.");
        ValidateActor(actorKind, actorId, action == DictionaryCorrectionReviewAction.Stale);
        if (reason is not null && (reason.Length > 2048 || reason != reason.Trim() || reason.Length == 0)
            || action == DictionaryCorrectionReviewAction.Denied && reason is null)
            throw new ArgumentException("A bounded decision reason is required.");
        if ((action == DictionaryCorrectionReviewAction.Applied) != (appliedAudit is not null))
            throw new ArgumentException("Only application has an audit.");
        Action = action;
        ExpectedVersion = expectedVersion;
        ResultVersion = expectedVersion + 1;
        ActorKind = actorKind;
        ActorId = actorId;
        Reason = reason;
        AppliedAudit = appliedAudit is null ? null : DictionaryCorrectionValue.JsonObject(appliedAudit, 262144);
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }

    public Guid ProposalId { get; private set; }
    public Guid? ReviewRevisionId { get; private set; }
    public Guid CommandId { get; private set; }
    public DictionaryCorrectionReviewAction Action { get; private set; }
    public int ExpectedVersion { get; private set; }
    public int ResultVersion { get; private set; }
    public DictionaryCorrectionReviewerKind ActorKind { get; private set; }
    public string ActorId { get; private set; }
    public string? Reason { get; private set; }
    public string? AppliedAudit { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    internal static void ValidateActor(DictionaryCorrectionReviewerKind kind, string subject, bool allowSystem)
    {
        if (!Enum.IsDefined(kind) || string.IsNullOrWhiteSpace(subject) || subject != subject.Trim()
            || subject.Length > 256 || subject.Any(char.IsControl)
            || kind == DictionaryCorrectionReviewerKind.WindowsSid && !Regex.IsMatch(subject, "^S-1-[0-9-]+$")
            || kind == DictionaryCorrectionReviewerKind.System && (!allowSystem || subject != "lexiloop-correction-store"))
            throw new ArgumentException("An authenticated bounded actor is required.");
    }
}
