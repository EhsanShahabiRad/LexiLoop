using System.Text.Json;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Review;

public sealed record DictionaryReviewer(DictionaryCorrectionReviewerKind Kind, string Subject);
public interface IDictionaryCorrectionReviewer
{
    DictionaryReviewer RequireAuthorized();
}

public sealed class DeniedDictionaryCorrectionReviewer : IDictionaryCorrectionReviewer
{
    public DictionaryReviewer RequireAuthorized() => throw new UnauthorizedAccessException("Dictionary review is disabled.");
}

public sealed record DictionaryReviewCommand(Guid CommandId, Guid ProposalId, int ExpectedVersion,
    DictionaryCorrectionReviewAction Action, Guid? ObservationId = null, Guid? DraftId = null,
    string? Patch = null, string? Reason = null);
public sealed record DictionaryReviewReceipt(Guid CommandId, Guid ProposalId, Guid EventId,
    DictionaryCorrectionReviewAction Action, int ResultVersion, Guid? DraftId, string? AppliedAudit);
public sealed record DictionaryReviewSummary(Guid Id, Guid OwnerId, DictionaryCorrectionOperationKind Operation,
    DictionaryCorrectionStatus Status, int Version, Guid? SelectedDraftId, DateTime CreatedAtUtc);
public sealed record DictionaryReviewDetail(DictionaryReviewSummary Proposal, string CapturedBase,
    JsonElement? Current, string? CurrentError, JsonElement Observations, JsonElement Drafts, JsonElement History);

public interface IDictionaryCorrectionReviewStore
{
    Task<IReadOnlyList<DictionaryReviewSummary>> ListAsync(DictionaryReviewer actor, int offset, int take,
        CancellationToken token);
    Task<DictionaryReviewDetail?> ShowAsync(DictionaryReviewer actor, Guid proposalId, CancellationToken token);
    Task<DictionaryReviewReceipt> ExecuteAsync(DictionaryReviewer actor, DictionaryReviewCommand command,
        CancellationToken token);
}

public sealed class DictionaryCorrectionReviewService(
    IDictionaryCorrectionReviewer reviewer, IDictionaryCorrectionReviewStore store)
{
    public Task<IReadOnlyList<DictionaryReviewSummary>> ListAsync(int offset = 0, int take = 25,
        CancellationToken token = default)
    {
        var actor = reviewer.RequireAuthorized();
        if (offset < 0 || take is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(take));
        return store.ListAsync(actor, offset, take, token);
    }

    public Task<DictionaryReviewDetail?> ShowAsync(Guid id, CancellationToken token = default)
    {
        var actor = reviewer.RequireAuthorized();
        if (id == Guid.Empty) throw new ArgumentException("A proposal ID is required.");
        return store.ShowAsync(actor, id, token);
    }

    public Task<DictionaryReviewReceipt> ExecuteAsync(DictionaryReviewCommand command, CancellationToken token = default)
    {
        var actor = reviewer.RequireAuthorized();
        ValidateCommand(command);
        return store.ExecuteAsync(actor, command, token);
    }

    public static void ValidateCommand(DictionaryReviewCommand command)
    {
        if (command.CommandId == Guid.Empty || command.ProposalId == Guid.Empty
            || command.ExpectedVersion is < 1 or > 64 || !Enum.IsDefined(command.Action)
            || command.Action == DictionaryCorrectionReviewAction.Stale)
            throw new ArgumentException("A bounded explicit operator command is required.");
        if (command.Reason is not null && (command.Reason.Length > 2048 || command.Reason.Trim() != command.Reason
            || command.Reason.Length == 0) || command.Action == DictionaryCorrectionReviewAction.Denied && command.Reason is null)
            throw new ArgumentException("A bounded reason is required.");
        if (command.Action == DictionaryCorrectionReviewAction.Edited)
        {
            if (!command.ObservationId.HasValue || command.ObservationId == Guid.Empty || command.DraftId.HasValue
                || command.Patch is null) throw new ArgumentException("Edit requires an observation and patch.");
            DictionaryCorrectionReviewPatch.Parse(command.Patch, allowConfirmation: command.Reason is not null);
        }
        else if (command.Patch is not null || command.ObservationId.HasValue
            || command.Action is DictionaryCorrectionReviewAction.Approved or DictionaryCorrectionReviewAction.Applied
                && (!command.DraftId.HasValue || command.DraftId == Guid.Empty))
            throw new ArgumentException("A decision requires the exact draft and no patch.");
    }
}
