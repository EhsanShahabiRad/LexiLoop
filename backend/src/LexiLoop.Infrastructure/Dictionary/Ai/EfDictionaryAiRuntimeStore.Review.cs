using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryCorrectionReviewStore
{
    private void AuthorizeReview(DictionaryReviewer actor)
    {
        var current = (correctionReviewer ?? new DeniedDictionaryCorrectionReviewer()).RequireAuthorized();
        if (current != actor || current.Kind == DictionaryCorrectionReviewerKind.System)
            throw new UnauthorizedAccessException("The authenticated reviewer changed.");
    }

    private static DictionaryReviewSummary ReviewSummary(DictionaryCorrectionProposal p) =>
        new(p.Id, p.WordLexemeId, p.OperationKind, p.Status, p.ReviewVersion, p.SelectedReviewRevisionId, p.CreatedAtUtc);

    public async Task<IReadOnlyList<DictionaryReviewSummary>> ListAsync(DictionaryReviewer actor, int offset, int take,
        CancellationToken token)
    {
        AuthorizeReview(actor);
        if (offset < 0 || take is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(take));
        await using var db = Open();
        db.Database.SetCommandTimeout(30);
        return (await db.DictionaryCorrectionProposals.AsNoTracking().OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.Id)
            .Skip(offset).Take(take).ToArrayAsync(token)).Select(ReviewSummary).ToArray();
    }

    public async Task<DictionaryReviewDetail?> ShowAsync(DictionaryReviewer actor, Guid proposalId, CancellationToken token)
    {
        AuthorizeReview(actor);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
        bounded.CancelAfter(TimeSpan.FromSeconds(30));
        token = bounded.Token;
        await using var db = Open();
        db.Database.SetCommandTimeout(30);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var proposal = await db.DictionaryCorrectionProposals.AsNoTracking().Include(p => p.Revisions)
            .SingleOrDefaultAsync(p => p.Id == proposalId, token);
        if (proposal is null) return null;
        JsonElement? current = null;
        string? error = null;
        try
        {
            var owner = await GraphAsync(db, proposal.WordLexemeId, token) ?? throw new InvalidOperationException("Owner unavailable.");
            var capture = await ReviewCaptureAsync(db, proposal, owner, token);
            current = JsonSerializer.SerializeToElement(new
            {
                matchesCapture = SameCorrectionBase(proposal.BaseSnapshot, capture),
                capture = JsonNode.Parse(capture),
                rows = ReviewRows(db, owner), components = owner.ComponentStates.OrderBy(s => s.Id).Select(s => ScalarRow(db, s))
            }, Json);
        }
        catch (Exception e) when (ReviewContextFailure(e)) { error = "current_context_unavailable"; }
        var drafts = await db.DictionaryCorrectionReviewRevisions.AsNoTracking().Where(x => x.ProposalId == proposalId)
            .OrderBy(x => x.RevisionNumber).ToArrayAsync(token);
        var history = await db.DictionaryCorrectionReviewEvents.AsNoTracking().Where(x => x.ProposalId == proposalId)
            .OrderBy(x => x.ResultVersion).ToArrayAsync(token);
        AuthorizeReview(actor);
        return new(ReviewSummary(proposal), proposal.BaseSnapshot, current, error,
            JsonSerializer.SerializeToElement(proposal.Revisions.OrderBy(x => x.RevisionNumber).Select(x => ScalarRow(db, x)), Json),
            JsonSerializer.SerializeToElement(drafts, Json), JsonSerializer.SerializeToElement(history, Json));
    }

    public async Task<DictionaryReviewReceipt> ExecuteAsync(DictionaryReviewer actor, DictionaryReviewCommand command,
        CancellationToken token)
    {
        AuthorizeReview(actor);
        // The application validation is also enforced for direct store callers.
        DictionaryCorrectionReviewService.ValidateCommand(command);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
        bounded.CancelAfter(TimeSpan.FromSeconds(30));
        for (var attempt = 0; ; attempt++)
        {
            try { return await ExecuteReviewCoreAsync(actor, command, bounded.Token); }
            catch (Exception e) when (attempt < 2 && FindDatabaseException(e) is PostgresException { SqlState: "40001" or "40P01" })
            { await Task.Delay(20, bounded.Token); }
            catch (Exception e) when (e is DbUpdateException || FindDatabaseException(e) is not null)
            {
                // A connection failure during commit may still have committed. Resolve the immutable receipt.
                await using var confirmation = Open();
                confirmation.Database.SetCommandTimeout(5);
                var receipt = await ReplayReviewAsync(confirmation, actor, command, bounded.Token);
                if (receipt is not null) return receipt;
                throw new InvalidOperationException("The review transaction did not produce a confirmed receipt.", e);
            }
        }
    }

    private async Task<DictionaryReviewReceipt> ExecuteReviewCoreAsync(DictionaryReviewer actor,
        DictionaryReviewCommand command, CancellationToken token)
    {
        AuthorizeReview(actor);
        await using var db = Open();
        db.Database.SetCommandTimeout(30);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", token);
        await LockAsync(db, token);
        var replay = await ReplayReviewAsync(db, actor, command, token);
        if (replay is not null) return replay;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM dictionary_correction_proposals WHERE id={command.ProposalId} FOR UPDATE", token);
        var proposal = await db.DictionaryCorrectionProposals.Include(p => p.Revisions)
            .SingleOrDefaultAsync(p => p.Id == command.ProposalId, token)
            ?? throw new KeyNotFoundException("Correction proposal not found.");
        if (proposal.ReviewVersion != command.ExpectedVersion || proposal.ReviewVersion >= 65
            || proposal.Status is not (DictionaryCorrectionStatus.Pending or DictionaryCorrectionStatus.Approved))
            throw new InvalidOperationException("Review state or version conflict.");
        await LockReviewOwnerAsync(db, proposal.WordLexemeId, token);
        var owner = await GraphAsync(db, proposal.WordLexemeId, token);
        await LockReviewReferencesAsync(db, proposal.WordLexemeId, proposal.ReferenceLanguageId, token);
        string? capture = null;
        var staleReason = DictionaryCorrectionStaleReason.OwnerContextUnavailable;
        try
        {
            using var original = JsonDocument.Parse(proposal.BaseSnapshot);
            if (original.RootElement.GetProperty("profileVersion").GetString() != "de-verb-v1"
                || owner?.ComponentStates.Any(s => s.CompletenessProfileVersion != (s.ComponentType == DictionaryComponentType.SenseDefinitions
                    ? (s.CompletenessProfileVersion=="translation-definition-v1" ? "translation-definition-v1" : "reference-definition-v1") : "de-verb-v1")) == true)
                staleReason = DictionaryCorrectionStaleReason.ProfileChanged;
            else if (owner is not null) capture = await ReviewCaptureAsync(db, proposal, owner, token);
        }
        catch (Exception e) when (ReviewContextFailure(e)) { }
        if (capture is null || !SameCorrectionBase(proposal.BaseSnapshot, capture))
        {
            proposal.MarkStale(capture is null ? staleReason
                : DictionaryCorrectionStaleReason.CanonicalContextChanged, clock.UtcNow);
            AuthorizeReview(actor);
            await db.SaveChangesAsync(token);
            AuthorizeReview(actor);
            await transaction.CommitAsync(token);
            throw new InvalidOperationException("Canonical context changed; proposal marked stale. No content was applied.");
        }

        DictionaryCorrectionReviewRevision? draft = null;
        string? audit = null;
        if (command.Action == DictionaryCorrectionReviewAction.Edited)
        {
            var observation = proposal.Revisions.SingleOrDefault(r => r.Id == command.ObservationId)
                ?? throw new ArgumentException("Observation belongs to another proposal.");
            var number = await db.DictionaryCorrectionReviewRevisions.Where(r => r.ProposalId == proposal.Id)
                .Select(r => (int?)r.RevisionNumber).MaxAsync(token) ?? 0;
            if (number >= 16) throw new InvalidOperationException("Review draft capacity reached.");
            var patch = DictionaryCorrectionReviewPatch.Parse(command.Patch!, allowConfirmation: true);
            ValidateConfirmation(proposal, observation, patch, command.Reason);
            var normalized = JsonSerializer.Serialize(new { schemaVersion = DictionaryCorrectionReviewPatch.Version,
                items = patch }, DictionaryCorrectionReviewPatch.Json);
            await RequireCorrectionJsonSizeAsync(db, normalized, 65536, token);
            var before = await ReviewBaseAsync(db, proposal, observation.Id, owner!, capture, patch, token);
            if (patch.Count != 0)
                PreviewReviewPatch(db, proposal, owner!, patch, false, Guid.Parse("00000000-0000-0000-0000-000000000001"));
            draft = new(proposal.Id, observation.Id, number + 1, before, normalized, actor.Kind, actor.Subject, clock.UtcNow);
            db.DictionaryCorrectionReviewRevisions.Add(draft);
            // Insert the immutable draft before setting the circular selected-draft FK.
            await db.SaveChangesAsync(token);
        }
        else if (command.Action != DictionaryCorrectionReviewAction.Denied)
        {
            draft = await db.DictionaryCorrectionReviewRevisions.SingleOrDefaultAsync(
                r => r.ProposalId == proposal.Id && r.Id == command.DraftId, token)
                ?? throw new ArgumentException("Exact review draft not found.");
            var patch = DictionaryCorrectionReviewPatch.Parse(draft.PatchPayload, allowConfirmation: true);
            var observation = proposal.Revisions.Single(revision => revision.Id == draft.ObservationRevisionId);
            ValidateConfirmation(proposal, observation, patch, command.Reason);
            var current = await ReviewBaseAsync(db, proposal, draft.ObservationRevisionId, owner!, capture, patch, token);
            if (!JsonNode.DeepEquals(JsonNode.Parse(current), JsonNode.Parse(draft.BaseSnapshot)))
            {
                proposal.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, clock.UtcNow);
                await db.SaveChangesAsync(token);
                AuthorizeReview(actor);
                await transaction.CommitAsync(token);
                throw new InvalidOperationException("Draft before-values changed; proposal marked stale.");
            }
            if (command.Action == DictionaryCorrectionReviewAction.Applied)
            {
                if (proposal.Status != DictionaryCorrectionStatus.Approved || proposal.SelectedReviewRevisionId != draft.Id)
                    throw new InvalidOperationException("Only the exact approved draft can be applied.");
                var overlaps = await db.DictionaryCorrectionProposals.Where(p => p.Id != proposal.Id
                    && p.WordLexemeId == proposal.WordLexemeId && p.ReferenceLanguageId == proposal.ReferenceLanguageId
                    && (p.Status == DictionaryCorrectionStatus.Pending || p.Status == DictionaryCorrectionStatus.Approved))
                    .ToArrayAsync(token);
                if (patch.Count == 0 ? overlaps.Length != 0 : overlaps.Any(p => ReviewOverlaps(p, patch)))
                    throw new InvalidOperationException("Another unresolved proposal overlaps this patch.");
                if (patch.Count == 0)
                    audit = await ConfirmationAuditAsync(db, proposal, observation, owner!, command.Reason!, token);
                else
                {
                    var source = await db.DictionarySources.SingleOrDefaultAsync(s => s.Name == "LexiLoop reviewed corrections"
                        && s.Version == DictionaryCorrectionReviewPatch.Version, token);
                    if (source is null)
                    {
                        source = new("LexiLoop reviewed corrections", DictionarySourceKind.Manual, DictionaryCorrectionReviewPatch.Version);
                        db.DictionarySources.Add(source);
                    }
                    if (source.Kind != DictionarySourceKind.Manual || !source.IsActive)
                        throw new InvalidOperationException("Manual correction provenance is unavailable.");
                    var before = ReviewRows(db, owner!, patch);
                    var componentBefore = owner!.ComponentStates.OrderBy(s => s.Id).Select(s => ScalarRow(db, s)).ToArray();
                    PreviewReviewPatch(db, proposal, owner, patch, true, source.Id);
                    InvalidateReviewComponents(db, owner, patch, clock.UtcNow);
                    AuthorizeReview(actor);
                    await db.SaveChangesAsync(token);
                    // JSONB canonicalization and timestamp precision belong to PostgreSQL. Audit actual stored values
                    // inside the same transaction, before the immutable application event is written.
                    foreach (var row in ReviewEntities(owner).Where(x => patch.Any(i => i.TargetId == x.Id)))
                        await db.Entry(row.Row).ReloadAsync(token);
                    foreach (var state in owner.ComponentStates) await db.Entry(state).ReloadAsync(token);
                    audit = JsonSerializer.Serialize(new
                    {
                        schemaVersion = "lexiloop-correction-apply-audit-v1", before,
                        after = ReviewRows(db, owner, patch), componentBefore,
                        componentAfter = owner.ComponentStates.OrderBy(s => s.Id).Select(s => ScalarRow(db, s)).ToArray(),
                        sourceId = source.Id
                    }, Json);
                    await RequireCorrectionJsonSizeAsync(db, audit, 262144, token);
                }
            }
            else if (patch.Count != 0)
                PreviewReviewPatch(db, proposal, owner!, patch, false, Guid.Parse("00000000-0000-0000-0000-000000000001"));
        }
        proposal.Decide(command.CommandId, command.Action, command.ExpectedVersion,
            draft?.Id ?? command.DraftId, actor.Kind, actor.Subject, command.Reason, audit, clock.UtcNow);
        AuthorizeReview(actor);
        await db.SaveChangesAsync(token);
        AuthorizeReview(actor);
        await transaction.CommitAsync(token);
        await using var reread = Open();
        return await ReplayReviewAsync(reread, actor, command, token)
            ?? throw new InvalidOperationException("Committed review receipt is unavailable.");
    }

    private async Task<DictionaryReviewReceipt?> ReplayReviewAsync(LexiLoopDbContext db, DictionaryReviewer actor,
        DictionaryReviewCommand command, CancellationToken token)
    {
        AuthorizeReview(actor);
        var e = await db.DictionaryCorrectionReviewEvents.AsNoTracking().SingleOrDefaultAsync(x => x.CommandId == command.CommandId, token);
        if (e is null) return null;
        var matches = e.ProposalId == command.ProposalId && e.Action == command.Action && e.ExpectedVersion == command.ExpectedVersion
            && e.ActorKind == actor.Kind && e.ActorId == actor.Subject && e.Reason == command.Reason;
        if (command.Action == DictionaryCorrectionReviewAction.Edited)
        {
            var d = await db.DictionaryCorrectionReviewRevisions.AsNoTracking().SingleAsync(x => x.Id == e.ReviewRevisionId, token);
            var patch = DictionaryCorrectionReviewPatch.Parse(command.Patch!, allowConfirmation: true);
            var normalized = JsonSerializer.Serialize(new { schemaVersion = DictionaryCorrectionReviewPatch.Version, items = patch },
                DictionaryCorrectionReviewPatch.Json);
            matches &= d.ObservationRevisionId == command.ObservationId
                && JsonNode.DeepEquals(JsonNode.Parse(d.PatchPayload), JsonNode.Parse(normalized));
        }
        else matches &= e.ReviewRevisionId == command.DraftId;
        if (!matches) throw new InvalidOperationException("Command ID was already used for different input.");
        return new(e.CommandId, e.ProposalId, e.Id, e.Action, e.ResultVersion, e.ReviewRevisionId, e.AppliedAudit);
    }

    private async Task<string> ReviewCaptureAsync(LexiLoopDbContext db, DictionaryCorrectionProposal p,
        WordLexeme owner, CancellationToken token)
    {
        var observation = p.Revisions.OrderByDescending(r => r.RevisionNumber).FirstOrDefault()
            ?? throw new InvalidOperationException("Observation unavailable.");
        using var original = JsonDocument.Parse(p.BaseSnapshot);
        if (original.RootElement.GetProperty("profileVersion").GetString() != "de-verb-v1")
            throw new InvalidOperationException("Profile changed.");
        var identity = LexiLoop.Application.Dictionary.Ai.DictionaryAiIdentityContract.IsIdentity(observation.ProviderSchemaVersion)
            ? CorrectionScopedIdentity(original.RootElement.GetProperty("context")) : null;
        if (identity is not null) await ValidateQueryOwnerEvidenceAsync(db, owner, identity, true, token);
        var work = CurrentCorrectionWork(p.OperationKind, observation.ProviderSchemaVersion, owner, p.ReferenceLanguageId, identity, original.RootElement.GetProperty("context"));
        return await CorrectionBaseAsync(db, work, p.ReferenceLanguageId, token);
    }

    private static bool ReviewContextFailure(Exception e) => FindDatabaseException(e) is null
        && e is JsonException or KeyNotFoundException or InvalidOperationException
            or LexiLoop.Application.Dictionary.Ai.DictionaryAiContractException
            or LexiLoop.Application.Dictionary.Ai.DictionaryAiProviderException;

    private static bool ReviewOverlaps(DictionaryCorrectionProposal other, IReadOnlyList<DictionaryReviewPatchItem> patch)
    {
        using var doc = JsonDocument.Parse(other.BaseSnapshot);
        var ids = doc.RootElement.GetProperty("targetBindings").EnumerateArray()
            .Select(x => x.GetProperty("canonicalId").GetGuid()).ToHashSet();
        // Grammar/core/sense changes also share owner freshness; conservatively retain unresolved blockers.
        return other.OperationKind is DictionaryCorrectionOperationKind.CoreCoverage or DictionaryCorrectionOperationKind.SenseInventory
            || patch.Any(x => ids.Contains(x.TargetId) || x.Kind is "sense" or "grammar" or "form");
    }

    private static async Task LockReviewOwnerAsync(LexiLoopDbContext db, Guid id, CancellationToken token)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT w.id FROM words w JOIN word_lexemes l ON l.word_id=w.id WHERE l.id={id} FOR UPDATE OF w", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT sibling.id FROM word_lexemes sibling WHERE sibling.word_id=(SELECT word_id FROM word_lexemes WHERE id={id}) ORDER BY sibling.id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM word_senses WHERE word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT t.id FROM sense_translations t JOIN word_senses s ON s.id=t.sense_id WHERE s.word_lexeme_id={id} ORDER BY t.id FOR UPDATE OF t", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM word_forms WHERE word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM word_grammar_profiles WHERE word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM pronunciations WHERE word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM dictionary_component_states WHERE word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM lexical_relations WHERE source_word_lexeme_id={id} ORDER BY id FOR UPDATE", token);
    }

    private static async Task LockReviewReferencesAsync(LexiLoopDbContext db, Guid id, Guid reference, CancellationToken token)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM languages WHERE id={reference} OR id=(SELECT w.language_id FROM words w JOIN word_lexemes l ON l.word_id=w.id WHERE l.id={id}) ORDER BY id FOR SHARE", token);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM parts_of_speech WHERE id=(SELECT part_of_speech_id FROM word_lexemes WHERE id={id}) FOR SHARE", token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT w.id FROM words w WHERE
            EXISTS (SELECT 1 FROM sense_translations t JOIN word_senses s ON s.id=t.sense_id
                    WHERE s.word_lexeme_id={id} AND t.target_word_id=w.id)
            OR EXISTS (SELECT 1 FROM lexical_relations r WHERE r.source_word_lexeme_id={id} AND r.target_word_id=w.id)
            ORDER BY w.id FOR UPDATE
            """, token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT l.id FROM word_lexemes l WHERE
            EXISTS (SELECT 1 FROM sense_translations t JOIN word_senses s ON s.id=t.sense_id
                    WHERE s.word_lexeme_id={id} AND t.target_word_lexeme_id=l.id)
            OR EXISTS (SELECT 1 FROM lexical_relations r WHERE r.source_word_lexeme_id={id} AND r.target_word_lexeme_id=l.id)
            ORDER BY l.id FOR UPDATE
            """, token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT s.id FROM word_senses s WHERE EXISTS
            (SELECT 1 FROM lexical_relations r WHERE r.source_word_lexeme_id={id} AND r.target_sense_id=s.id)
            ORDER BY s.id FOR UPDATE
            """, token);
    }

}
