using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private readonly Dictionary<Guid, QueryOwnedWork> queryWorks = [];

    private sealed record QueryOwnedWork(Guid RootId, Guid JobId, DictionaryAiStageWork Work,
        OpenAiDictionaryCallLimiter.Escrow Escrow);

    private async Task<bool> AddQueryJobAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryJobPurpose purpose, DictionaryAiStage stage, string schema,
        Guid? page, Guid? candidate, Guid? owner, CancellationToken token)
    {
        if (root.LimitsVersion != DictionaryQueryCapacity.LimitsVersion)
            throw new DictionaryAiProviderException("context_changed");
        var ownerScoped = purpose is DictionaryQueryJobPurpose.Assessment or DictionaryQueryJobPurpose.Optional;
        var local = db.DictionaryQueryJobs.Local.Where(item => item.OperationId == root.Id).ToArray();
        if (local.Any(item => item.Purpose == purpose && item.Stage == stage
            && item.PageId == page && (ownerScoped || item.CandidateId == candidate) && item.WordLexemeId == owner)
            || await db.DictionaryQueryJobs.AnyAsync(item => item.OperationId == root.Id && item.Purpose == purpose
                && item.Stage == stage && item.PageId == page && (ownerScoped || item.CandidateId == candidate) && item.WordLexemeId == owner, token))
            return true;
        if (await db.DictionaryQueryJobs.CountAsync(item => item.OperationId == root.Id, token)
            + local.Count(item => db.Entry(item).State == EntityState.Added) >= DictionaryQueryCapacity.MaximumRetainedJobs)
            throw new DictionaryAiProviderException("retention_capacity");
        var pending = await db.DictionaryQueryJobs.CountAsync(item => item.State == DictionaryQueryJobState.Pending
            || item.State == DictionaryQueryJobState.WaitingExternal, token);
        var assessments = await db.DictionaryAiWorkItems.CountAsync(item =>
            CoverageSchemas.Contains(item.SchemaVersion) && item.Status == DictionaryAiWorkStatus.Pending, token);
        if (pending + assessments + db.DictionaryQueryJobs.Local.Count(item => db.Entry(item).State == EntityState.Added) >= 100)
            return false;
        db.DictionaryQueryJobs.Add(new(root.Id, purpose, stage, schema, page, candidate, owner, clock.UtcNow));
        return true;
    }

    private async Task<bool> AddQueryPageAsync(LexiLoopDbContext db, DictionaryQueryOperation root, int number, CancellationToken token)
    {
        var page = db.DictionaryQueryPages.Local.SingleOrDefault(item => item.OperationId == root.Id && item.PageNumber == number)
            ?? await db.DictionaryQueryPages.SingleOrDefaultAsync(item => item.OperationId == root.Id && item.PageNumber == number, token);
        if (page is null)
        {
            page = new(root.Id, number, clock.UtcNow);
            db.DictionaryQueryPages.Add(page);
        }
        return await AddQueryJobAsync(db, root, DictionaryQueryJobPurpose.Discovery, DictionaryAiStage.QueryResolution,
            DictionaryQueryDiscoveryContract.SchemaVersion, page.Id, null, null, token);
    }

    private async Task<IReadOnlyList<Guid>> EligibleQueryAssessmentIdsAsync(LexiLoopDbContext db, Guid reference,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken token, Guid? operationId = null)
    {
        var eligible = new List<Guid>();
        foreach (var match in matches.Where(item => item.Lexeme.PartOfSpeechCode == "verb").Take(16))
        {
            var owner = (await GraphAsync(db, match.Lexeme.Id, token))!;
            if (ReadIdentity(owner) is null)
            {
                var operation = operationId.HasValue
                    ? db.DictionaryQueryOperations.Local.SingleOrDefault(item => item.Id == operationId.Value)
                        ?? await db.DictionaryQueryOperations.SingleAsync(item => item.Id == operationId.Value, token)
                    : null;
                var candidate = operation is not null
                    ? await QueryIdentityCandidateAsync(db, operation, owner, token) : null;
                if (candidate is null || candidate.State is DictionaryQueryCandidateState.Blocked or DictionaryQueryCandidateState.Failed)
                    continue;
                try { await QueryEffectiveIdentityAsync(db, operationId!.Value, owner, candidate, token); }
                catch (DictionaryAiProviderException) { continue; }
            }
            if (!UsableCore(owner, reference)
                || BlockedCore(owner, reference) || FreshCore(owner, reference, clock.UtcNow)
                || await CorrectionAdmissionAsync(db, owner.Id, reference, token) is not null) continue;
            if (await db.DictionaryQueryJobs.AnyAsync(item => item.WordLexemeId == owner.Id
                && item.Purpose == DictionaryQueryJobPurpose.Assessment
                && item.State == DictionaryQueryJobState.Failed && item.CompletedAtUtc > clock.UtcNow.AddMinutes(-15), token)) continue;
            eligible.Add(owner.Id);
        }
        return eligible;
    }

    private async Task AddEligibleQueryAssessmentsAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken token)
    {
        foreach (var owner in await EligibleQueryAssessmentIdsAsync(db, root.ReferenceLanguageId, matches, token, root.Id))
        {
            var graph = await GraphAsync(db, owner, token)
                ?? throw new DictionaryAiProviderException("context_changed");
            var candidate = await QueryIdentityCandidateAsync(db, root, graph, token);
            await TransferUnstartedCoverageAsync(db, owner, root.ReferenceLanguageId, token);
            if (!await AddQueryJobAsync(db, root, DictionaryQueryJobPurpose.Assessment, DictionaryAiStage.SenseInventory,
                DictionaryCoreCoverageDiagnosticsContract.SchemaVersion, null,
                candidate?.OperationId == root.Id ? candidate.Id : null, owner, token))
                throw new DictionaryAiProviderException("queue_capacity");
            if (candidate is not null && candidate.OperationId != root.Id)
                await PersistInheritedQueryProofAsync(db, root, owner, candidate, token);
        }
    }

    private async Task TransferUnstartedCoverageAsync(LexiLoopDbContext db, Guid owner, Guid reference, CancellationToken token)
    {
        var ids = await db.DictionaryAiWorkItems.Where(item => CoverageSchemas.Contains(item.SchemaVersion)
            && item.ComponentState != null && item.ComponentState.WordLexemeId == owner
            && item.ReferenceLanguageId == reference && item.Status == DictionaryAiWorkStatus.Pending && item.AttemptCount == 0)
            .Select(item => item.Id).ToArrayAsync(token);
        if (ids.Length == 0) return;
        await db.DictionaryAiWorkItems.Where(item => ids.Contains(item.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Cancelled)
                .SetProperty(item => item.LastFailureCode, "core_priority").SetProperty(item => item.CompletedAtUtc, clock.UtcNow)
                .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), token);
    }

    private async Task<DictionaryQueryOperation?> AdmitQueuedCoverageAsync(LexiLoopDbContext db,
        DateTime requestedAtUtc, CancellationToken token)
    {
        if (await db.DictionaryQueryOperations.CountAsync(token) >= 100) return null;
        var (learning, reference) = await LanguagesAsync(db, token);
        var queued = await db.DictionaryAiWorkItems.Where(item => CoverageSchemas.Contains(item.SchemaVersion)
            && item.Status == DictionaryAiWorkStatus.Pending && item.AttemptCount == 0
            && item.LearningLanguageId == learning && item.ReferenceLanguageId == reference
            && item.ComponentState != null).OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id)
            .Select(item => item.ComponentState!.WordLexemeId).Take(100).ToArrayAsync(token);
        foreach (var id in queued.Distinct())
        {
            var owner = await GraphAsync(db, id, token);
            if (owner is null) continue;
            var request = new DictionaryResolutionRequest(owner.Word.Text, "de", "de", "en");
            var matches = await QueryMatchesAsync(db, request, token);
            if (!(await EligibleQueryAssessmentIdsAsync(db, reference, matches, token)).Contains(id))
                continue;
            if (await CoverageConflictExceptUnstartedAssessmentAsync(db, id, clock.UtcNow, token)) continue;
            var context = await QueryContextAsync(db, request, token);
            if (matches.Count > 4096 || await db.DictionaryQueryResults.CountAsync(token) + matches.Count > 100000
                || !await QueryStorageFitsAsync(db, context, token)) return null;
            var root = new DictionaryQueryOperation(request.Text, learning, learning, reference,
                queryAllocation!.AllocationId, context, requestedAtUtc, clock.UtcNow);
            root.SkipDiscovery(clock.UtcNow);
            db.DictionaryQueryOperations.Add(root);
            await PublishQueryMatchesAsync(db, root, matches, token);
            await TransferUnstartedCoverageAsync(db, id, reference, token);
            if (!await AddQueryJobAsync(db, root, DictionaryQueryJobPurpose.Assessment, DictionaryAiStage.SenseInventory,
                DictionaryCoreCoverageDiagnosticsContract.SchemaVersion, null, null, id, token))
                throw new DictionaryAiProviderException("queue_capacity");
            return root;
        }
        return null;
    }

    private static Task<bool> CoverageConflictExceptUnstartedAssessmentAsync(LexiLoopDbContext db,
        Guid owner, DateTime now, CancellationToken token) =>
        db.DictionaryAiWorkItems.AnyAsync(item => item.ComponentState != null
            && item.ComponentState.WordLexemeId == owner
            && (item.Status == DictionaryAiWorkStatus.Pending
                    && (!CoverageSchemas.Contains(item.SchemaVersion) || item.AttemptCount > 0)
                || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), token);

    private async Task EnsureQueryIntentsAsync(LexiLoopDbContext db, DictionaryQueryOperation root, CancellationToken token)
    {
        if (root.DiscoveryState == DictionaryQueryDiscoveryState.Pending)
            await AddQueryPageAsync(db, root, root.NextPageNumber, token);
        var candidates = await db.DictionaryQueryCandidates.Where(item => item.OperationId == root.Id
            && (item.State == DictionaryQueryCandidateState.Pending || item.State == DictionaryQueryCandidateState.Working))
            .OrderBy(item => item.Ordinal).ToArrayAsync(token);
        foreach (var candidate in candidates)
        {
            var sense = await db.DictionaryQueryJobs.Where(item => item.CandidateId == candidate.Id
                && item.Purpose == DictionaryQueryJobPurpose.Core && item.Stage == DictionaryAiStage.SenseInventory)
                .SingleOrDefaultAsync(token);
            var stage = sense?.State == DictionaryQueryJobState.Completed ? "translation_completion" : "sense_inventory";
            await AddQueryJobAsync(db, root, DictionaryQueryJobPurpose.Core, Stage(stage),
                DictionaryAiIdentityContract.Schema(stage), null, candidate.Id,
                stage == "translation_completion" ? candidate.WordLexemeId : null, token);
        }
    }

    public Task<DictionaryAiStageWork?> AcquireQueryJobAsync(CancellationToken cancellationToken) =>
        AcquireLazyQueryJobAsync(cancellationToken);

    private static DictionaryAiWorkItem CreateQueryWorkItem(DictionaryQueryOperation root,
        DictionaryQueryJob job, DictionaryComponentState[] states, string key, bool hasOwner)
    {
        if (!hasOwner)
            return DictionaryAiWorkItem.CreateQueryResolution(key, root.LearningLanguageId, root.ReferenceLanguageId,
                root.QueryLanguageId, root.NormalizedQueryText, job.SchemaVersion);

        var anchor = job.Purpose == DictionaryQueryJobPurpose.Assessment
            ? states.Single(state => state.ComponentType == DictionaryComponentType.SenseInventory)
            : states[0];
        return DictionaryAiWorkItem.CreateComponentWork(key, job.Stage, anchor, root.LearningLanguageId,
            root.ReferenceLanguageId, anchor.ContentRevision, job.SchemaVersion, root.ProfileVersion);
    }

    private async Task<WordLexeme?> FindQueryCandidateOwnerAsync(LexiLoopDbContext db,
        DictionaryQueryCandidate candidate, DictionaryQueryOperation root, CancellationToken token)
    {
        var language = root.LearningLanguageId;
        var part = await db.PartsOfSpeech.Where(item => item.Code == candidate.PartOfSpeechCode).Select(item => item.Id).SingleAsync(token);
        var identity = new DictionaryAiLexicalIdentity(candidate.IdentityProfile!, candidate.VariantCode!);
        if (candidate.WordLexemeId.HasValue)
        {
            var bound = await GraphAsync(db, candidate.WordLexemeId.Value, token);
            if (bound is null || bound.Word.LanguageId != language || bound.Word.NormalizedText != candidate.Lemma
                || bound.PartOfSpeechId != part || bound.EntryKind != candidate.EntryKind)
                throw new DictionaryAiProviderException("context_changed");
            await QueryEffectiveIdentityAsync(db, root.Id, bound, candidate, token);
            return bound;
        }
        var word = await db.Words.SingleOrDefaultAsync(item => item.LanguageId == language && item.NormalizedText == candidate.Lemma, token);
        if (word is null) return null;
        var siblings = await IdentitySiblingsAsync(db, word.Id, part, candidate.EntryKind, token);
        if (siblings.Any(item => ReadIdentity(item) is null))
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        var matches = siblings.Where(item => ReadIdentity(item) == identity).ToArray();
        if (matches.Length > 1) throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        return matches.Length == 0 ? null : await GraphAsync(db, matches[0].Id, token);
    }

    private static bool CompleteQueryCore(WordLexeme owner, Guid reference) =>
        owner.Senses.Count > 0 && owner.Senses.All(sense => sense.Translations.Any(item =>
            item.TargetLanguageId == reference && !string.IsNullOrWhiteSpace(item.TranslationText)));
}
