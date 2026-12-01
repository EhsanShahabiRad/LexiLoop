using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static void ValidateConfirmation(DictionaryCorrectionProposal proposal,
        DictionaryCorrectionProposalRevision observation, IReadOnlyList<DictionaryReviewPatchItem> patch, string? reason)
    {
        if (patch.Count != 0) return;
        if (string.IsNullOrWhiteSpace(reason) || proposal.OperationKind != DictionaryCorrectionOperationKind.CoreCoverage
            || observation.ProviderSchemaVersion != DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
            || !DictionaryUncertaintyReviewContract.IsUncertainty(observation.ProposalPayload)
            || proposal.Revisions.Any(revision => !DictionaryUncertaintyReviewContract.IsUncertainty(revision.ProposalPayload)))
            throw new ArgumentException("Confirmation requires an uncertainty observation and an explicit review reason.");
        var details = DictionaryUncertaintyReviewContract.ReadPayload(observation.ProposalPayload).FailureDetails;
        var targets = CorrectionReferenceMap(proposal.BaseSnapshot);
        if (details.AffectedRefs.Any(reference => !targets.ContainsKey(reference)))
            throw new ArgumentException("Uncertainty references are outside the captured canonical scope.");
    }

    private async Task<string> ConfirmationAuditAsync(LexiLoopDbContext db, DictionaryCorrectionProposal proposal,
        DictionaryCorrectionProposalRevision observation, WordLexeme owner, string reason, CancellationToken token)
    {
        var details = DictionaryUncertaintyReviewContract.ReadPayload(observation.ProposalPayload).FailureDetails;
        using var snapshot = JsonDocument.Parse(proposal.BaseSnapshot);
        var bindings = snapshot.RootElement.GetProperty("targetBindings").EnumerateArray()
            .Where(binding => details.AffectedRefs.Contains(binding.GetProperty("targetRef").GetString()!)).ToArray();
        var entities = ReviewEntities(owner);
        var rows = bindings.OrderBy(binding => binding.GetProperty("canonicalId").GetGuid()).Select(binding =>
        {
            var id = binding.GetProperty("canonicalId").GetGuid();
            object row = id == owner.Id ? owner : entities.Single(entity => entity.Id == id).Row;
            return new { id, kind = binding.GetProperty("targetKind").GetString(), values = ScalarRow(db, row) };
        }).ToArray();
        var components = owner.ComponentStates.OrderBy(state => state.Id).Select(state => ScalarRow(db, state)).ToArray();
        var audit = JsonSerializer.Serialize(new
        {
            schemaVersion = "lexiloop-correction-apply-audit-v1", confirmation = true, reason,
            before = rows, after = rows, componentBefore = components, componentAfter = components,
            sourceId = (Guid?)null, reassessmentRequired = true
        }, Json);
        await RequireCorrectionJsonSizeAsync(db, audit, 262144, token);
        return audit;
    }

    private async Task<bool> HasPendingUncertaintyAsync(LexiLoopDbContext db, Guid ownerId,
        Guid reference, CancellationToken token)
    {
        _ = await CorrectionAdmissionAsync(db, ownerId, reference, token);
        return await db.Database.SqlQuery<Guid>($"""
            SELECT p.id AS "Value" FROM dictionary_correction_proposals p
            WHERE p.word_lexeme_id={ownerId} AND p.reference_language_id={reference}
                AND p.status IN ('pending','approved')
                AND EXISTS (SELECT 1 FROM dictionary_correction_proposal_revisions r
                    WHERE r.proposal_id=p.id AND r.proposal_payload->>'schemaVersion'={DictionaryUncertaintyReviewContract.Version})
            """).AnyAsync(token);
    }

    private async Task<Guid[]> ResolvedUncertaintyIdsAsync(LexiLoopDbContext db, Guid ownerId,
        Guid reference, CancellationToken token) =>
        await db.Database.SqlQuery<Guid>($"""
            SELECT p.id AS "Value" FROM dictionary_correction_proposals p
            WHERE p.word_lexeme_id={ownerId} AND p.reference_language_id={reference} AND p.status='applied'
                AND EXISTS (SELECT 1 FROM dictionary_correction_proposal_revisions r
                    WHERE r.proposal_id=p.id AND r.proposal_payload->>'schemaVersion'={DictionaryUncertaintyReviewContract.Version})
            ORDER BY p.id
            """).ToArrayAsync(token);
}
