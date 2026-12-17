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
    public async Task CommitQueryJobAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken)
    {
        if (DictionaryLazyContract.IsLazy(work.Scope.SchemaVersion) || work.Request is DictionaryAiPronunciationRequest)
        { await CommitLazyJobAsync(work, result, cancellationToken); return; }
        if (!queryWorks.TryGetValue(work.Permit.WorkItemId, out var owned) || !ReferenceEquals(work, owned.Work))
            throw new DictionaryAiProviderException("work_not_owned");
        if (work.Request is DictionaryQueryDiscoveryRequest discovery)
        {
            if (result is not DictionaryQueryDiscoveryResult page) throw new DictionaryAiProviderException("invalid_candidate");
            pageContract.ValidateResult(discovery, page);
            if (page.Status != "completed") throw new DictionaryAiProviderException(page.ReasonCode ?? "provider_unavailable");
        }
        else DictionaryAiRuntimeValidation.Validate(work, result);
        result = DictionaryAiCoreQualityContract.FreezeForPersistence(work, result);
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockAsync(db, cancellationToken);
        var (root, job) = await ValidateQueryWorkAsync(db, owned, cancellationToken);
        RequireRecordedCoreQuality(work, result, job);
        var source = await SourceAsync(db, work, cancellationToken);
        if (result is DictionaryQueryDiscoveryResult pageResult)
        {
            var accepted = pageContract.ValidateResult((DictionaryQueryDiscoveryRequest)work.Request, pageResult);
            var page = await db.DictionaryQueryPages.SingleAsync(item => item.Id == job.PageId, cancellationToken);
            var count = await db.DictionaryQueryCandidates.CountAsync(item => item.OperationId == root.Id, cancellationToken);
            foreach (var item in accepted.NovelCandidates)
            {
                var candidate = new DictionaryQueryCandidate(root.Id, page.Id, ++count, item.CandidateRef,
                    item.Lemma, item.PartOfSpeechCode, Enum.Parse<LexicalEntryKind>(item.EntryKind, true),
                    item.LexicalIdentity?.ProfileVersion, item.LexicalIdentity?.VariantCode, clock.UtcNow);
                if (item.ExistingLexemeRef is not null && item.PartOfSpeechCode == "verb")
                {
                    var ownerId = Id(item.ExistingLexemeRef);
                    var owner = await GraphAsync(db, ownerId, cancellationToken)
                        ?? throw new DictionaryAiProviderException("invalid_references");
                    if (owner.Word.LanguageId != root.LearningLanguageId || owner.Word.NormalizedText != candidate.Lemma
                        || owner.EntryKind != candidate.EntryKind
                        || !await db.PartsOfSpeech.AnyAsync(part => part.Id == owner.PartOfSpeechId
                            && part.Code == candidate.PartOfSpeechCode, cancellationToken))
                        throw new DictionaryAiProviderException("invalid_references");
                    await ValidateQueryOwnerEvidenceAsync(db, owner, item.LexicalIdentity!, true, cancellationToken);
                    if (await QueryBoundCandidateAsync(db, root.Id, ownerId, cancellationToken) is not null)
                        throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                    candidate.Bind(ownerId, clock.UtcNow);
                }
                db.DictionaryQueryCandidates.Add(candidate);
            }
            page.Commit(accepted.Exhausted, accepted.NovelCandidates.Count, accepted.DuplicateCount, source.Id, clock.UtcNow);
            root.AcceptPage(page.PageNumber, accepted.Exhausted, count, clock.UtcNow);
        }
        else
        {
            var candidate = job.CandidateId.HasValue
                ? await db.DictionaryQueryCandidates.SingleAsync(item => item.Id == job.CandidateId
                    && item.OperationId == root.Id, cancellationToken) : null;
            var owner = work.LexemeId.HasValue ? await GraphAsync(db, work.LexemeId.Value, cancellationToken) : null;
            if (owner is not null)
            {
                candidate ??= await QueryIdentityCandidateAsync(db, root, owner, cancellationToken);
                await QueryEffectiveIdentityAsync(db, root.Id, owner, candidate, cancellationToken);
            }
            if (owner is null)
            {
                if (candidate is null || result is not DictionaryAiSenseInventoryResult)
                    throw new DictionaryAiProviderException("context_changed");
                var lexical = new DictionaryAiIdentityCandidate(candidate.Lemma, candidate.PartOfSpeechCode,
                    Kind(candidate.EntryKind), RootRequest(root).QueryLanguage == "en" ? "reference_translation"
                        : Word.NormalizeSearch(candidate.Lemma) == Word.NormalizeSearch(root.NormalizedQueryText) ? "headword" : "inflected_form",
                    root.NormalizedQueryText, candidate.PageCandidateReference, null,
                    new(candidate.IdentityProfile!, candidate.VariantCode!));
                var created = await CommitIdentitiesAsync(db, new(DictionaryAiIdentityContract.Schema("query_resolution"),
                    "query_resolution", "completed", new("word", [lexical]), [], null), work,
                    root.LearningLanguageId, root.ReferenceLanguageId, source.Id, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                owner = await GraphAsync(db, created.Single().Owner, cancellationToken);
            }
            if (owner is null || BlockedCore(owner, root.ReferenceLanguageId)
                || await CorrectionAdmissionAsync(db, owner.Id, root.ReferenceLanguageId, cancellationToken) is not null)
                throw new DictionaryAiProviderException("pending_review");
            var semantic = DictionaryAiIdentityContract.SemanticResult(result);
            var additions = false;
            if (semantic is DictionaryCoreCoverageResult coverageResult)
            {
                await CommitQueryCoverageAsync(db, owner, coverageResult, root, source.Id, cancellationToken);
            }
            else
            {
                additions = semantic switch
                {
                    DictionaryAiSenseInventoryResult value => AddSenses(db, owner, value, root.LearningLanguageId, source.Id),
                    DictionaryAiTranslationCompletionResult value => await AddTranslationsAsync(db, owner, value,
                        root.ReferenceLanguageId, source.Id, cancellationToken, true),
                    DictionaryAiGrammarResult value => await AddGrammarAsync(db, owner, value, source.Id, cancellationToken),
                    DictionaryAiLexicalRelationsResult value => AddRelations(db, owner, value, root.LearningLanguageId, source.Id),
                    DictionaryAiPronunciationResult value => AddPronunciations(db, owner, value, root.LearningLanguageId, source.Id),
                    _ => throw new DictionaryAiProviderException("invalid_candidate")
                };
                await db.SaveChangesAsync(cancellationToken);
                var states = await EnsureStatesAsync(db, owner, work.Scope.Stage, root.ReferenceLanguageId, cancellationToken);
                foreach (var state in states)
                {
                    var revision = additions || state.CompletenessProfileVersion != root.ProfileVersion ? 1 : 0;
                    var status = work.Scope.Stage is "sense_inventory" or "translation_completion"
                        ? DictionaryComponentCoverageStatus.Usable
                        : Complete(semantic, owner) ? DictionaryComponentCoverageStatus.Complete : DictionaryComponentCoverageStatus.Partial;
                    await db.DictionaryComponentStates.Where(item => item.Id == state.Id).ExecuteUpdateAsync(set =>
                        set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + revision)
                            .SetProperty(item => item.CoverageStatus, status).SetProperty(item => item.CompletenessProfileVersion, root.ProfileVersion)
                            .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), cancellationToken);
                }
            }
            if (additions && work.Scope.Stage == "sense_inventory")
                await db.DictionaryComponentStates.Where(item => item.WordLexemeId == owner.Id
                    && (item.ComponentType == DictionaryComponentType.GrammarMorphology || item.ComponentType == DictionaryComponentType.LexicalRelations))
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + 1)
                        .SetProperty(item => item.CoverageStatus, DictionaryComponentCoverageStatus.Partial)
                        .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), cancellationToken);
            if (candidate is not null && job.Purpose == DictionaryQueryJobPurpose.Core)
            {
                candidate.Bind(owner.Id, clock.UtcNow);
                if (job.Stage == DictionaryAiStage.TranslationCompletion)
                {
                    var matches = await QueryMatchesAsync(db, RootRequest(root), cancellationToken);
                    if (!CompleteQueryCore(owner, root.ReferenceLanguageId) || !matches.Any(item => item.Lexeme.Id == owner.Id))
                        throw new DictionaryAiProviderException("not_query_bound");
                    candidate.MarkUsable(clock.UtcNow);
                }
            }
        }
        job.Finish(clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        await FinishQueryLeaseAsync(db, work, null, source.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var canonical = await QueryMatchesAsync(db, RootRequest(root), cancellationToken);
        await PublishQueryMatchesAsync(db, root, canonical, cancellationToken);
        await AddEligibleQueryAssessmentsAsync(db, root, canonical, cancellationToken);
        var currentContext = await QueryContextAsync(db, RootRequest(root), cancellationToken);
        if (!await QueryStorageFitsAsync(db, currentContext, cancellationToken, root.ContextJson))
            throw new DictionaryAiProviderException("retention_capacity");
        root.AdvanceContext(currentContext, clock.UtcNow);
        await EnsureQueryIntentsAsync(db, root, cancellationToken);
        await CompleteQueryMilestonesAsync(db, root, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        bindings[work.Permit.WorkItemId].Committed = true;
        bindings[work.Permit.WorkItemId].Finished = true;
    }

    private async Task CommitQueryCoverageAsync(LexiLoopDbContext db, WordLexeme owner,
        DictionaryCoreCoverageResult result, DictionaryQueryOperation root, Guid source, CancellationToken token)
    {
        var data = result.Data!;
        var newRefs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var addition in data.NewSenses)
        {
            var sense = addition.Sense;
            var row = owner.AddSense(root.LearningLanguageId, sense.DefinitionText, sense.UsageNote,
                sense.RegisterLabel, sense.DomainLabel,
                displayOrder: owner.Senses.Select(item => item.DisplayOrder).DefaultIfEmpty(-1).Max() + 1, sourceId: source);
            db.WordSenses.Add(row);
            newRefs.Add(addition.Reference, Ref(row.Id, "sense"));
        }
        var translations = data.NewTranslations.Select(item => newRefs.TryGetValue(item.SenseRef, out var mapped)
            ? item with { SenseRef = mapped } : item).ToArray();
        await AddTranslationsAsync(db, owner, new(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion,
            "translation_completion", "completed", new(data.AcceptedTranslationRefs, translations), [], null),
            root.ReferenceLanguageId, source, token, true);
        await db.SaveChangesAsync(token);
        if (data.NewSenses.Count > 0)
            await db.DictionaryComponentStates.Where(item => item.WordLexemeId == owner.Id
                && (item.ComponentType == DictionaryComponentType.GrammarMorphology
                    || item.ComponentType == DictionaryComponentType.LexicalRelations))
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + 1)
                    .SetProperty(item => item.CoverageStatus, DictionaryComponentCoverageStatus.Partial)
                    .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), token);
        var states = await EnsureCoverageStatesAsync(db, owner, root.ReferenceLanguageId, token);
        var changed = translations.Select(item => Id(item.SenseRef)).ToHashSet();
        foreach (var state in states)
        {
            var increment = state.CompletenessProfileVersion != root.ProfileVersion
                || (state.ComponentType == DictionaryComponentType.SenseInventory ? data.NewSenses.Count > 0
                    : state.WordSenseId.HasValue && changed.Contains(state.WordSenseId.Value)) ? 1 : 0;
            await db.DictionaryComponentStates.Where(item => item.Id == state.Id).ExecuteUpdateAsync(set =>
                set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + increment)
                    .SetProperty(item => item.ReviewedRevision, item => item.ContentRevision + increment)
                    .SetProperty(item => item.CoverageStatus, DictionaryComponentCoverageStatus.Complete)
                    .SetProperty(item => item.ReviewStatus, DictionaryComponentReviewStatus.AiReviewed)
                    .SetProperty(item => item.CompletenessProfileVersion, root.ProfileVersion)
                    .SetProperty(item => item.LastReviewSourceId, source)
                    .SetProperty(item => item.LastReviewedAtUtc, clock.UtcNow)
                    .SetProperty(item => item.NextReviewAtUtc, clock.UtcNow.AddMonths(6))
                    .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), token);
        }
    }

    private async Task CompleteQueryMilestonesAsync(LexiLoopDbContext db, DictionaryQueryOperation root, CancellationToken token)
    {
        var candidates = await db.DictionaryQueryCandidates.Where(item => item.OperationId == root.Id).ToArrayAsync(token);
        var supported = candidates.Where(item => item.PartOfSpeechCode == "verb").ToArray();
        if (root.DiscoveryState == DictionaryQueryDiscoveryState.Exhausted && supported.Length > 0
            && supported.All(item => item.State == DictionaryQueryCandidateState.Usable) && root.LastFailureCode is null)
            root.MarkCompactCoreReady(clock.UtcNow);
        var pending = await db.DictionaryQueryJobs.AnyAsync(item => item.OperationId == root.Id
            && (item.State == DictionaryQueryJobState.Pending || item.State == DictionaryQueryJobState.WaitingExternal
                || item.State == DictionaryQueryJobState.InProgress), token);
        pending |= db.DictionaryQueryJobs.Local.Any(item => item.OperationId == root.Id
            && item.State is DictionaryQueryJobState.Pending or DictionaryQueryJobState.WaitingExternal or DictionaryQueryJobState.InProgress);
        if (!pending && root.DiscoveryState != DictionaryQueryDiscoveryState.Running
            && supported.All(item => item.State is not (DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working)))
        {
            if (root.OptionalRequestedAtUtc.HasValue && root.LastFailureCode is null) root.CompleteOptional(clock.UtcNow);
            root.Close(clock.UtcNow, root.LastFailureCode ??
                (root.DiscoveryState != DictionaryQueryDiscoveryState.NotRequested && supported.Length == 0
                    ? "no_supported_result" : null));
        }
    }

    private async Task StopQueryAsync(LexiLoopDbContext db, DictionaryQueryOperation root, string reason, CancellationToken token)
    {
        var attempts = await db.DictionaryQueryAttempts.Where(item => item.OperationId == root.Id
            && (item.State == DictionaryQueryAttemptState.Prepared || item.State == DictionaryQueryAttemptState.Dispatching)).ToArrayAsync(token);
        foreach (var attempt in attempts)
        {
            if (attempt.State == DictionaryQueryAttemptState.Prepared) attempt.CancelBeforeDispatch(clock.UtcNow);
            else if (attempt.State == DictionaryQueryAttemptState.Dispatching)
            { attempt.MarkUnknown("unknown_billing"); SuspendForUnknownCost(); reason = "unknown_billing"; }
        }
        var jobs = await db.DictionaryQueryJobs.Where(item => item.OperationId == root.Id
            && (item.State == DictionaryQueryJobState.Pending || item.State == DictionaryQueryJobState.WaitingExternal
                || item.State == DictionaryQueryJobState.InProgress)).ToArrayAsync(token);
        foreach (var job in jobs)
        {
            if (job.State is not (DictionaryQueryJobState.Pending or DictionaryQueryJobState.WaitingExternal or DictionaryQueryJobState.InProgress)) continue;
            job.Finish(clock.UtcNow, reason, true);
            if (job.WorkItemId.HasValue)
                await db.DictionaryAiWorkItems.Where(item => item.Id == job.WorkItemId && item.Status == DictionaryAiWorkStatus.InProgress)
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Cancelled)
                        .SetProperty(item => item.LeaseToken, (Guid?)null).SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null)
                        .SetProperty(item => item.CompletedAtUtc, clock.UtcNow).SetProperty(item => item.UpdatedAtUtc, clock.UtcNow)
                        .SetProperty(item => item.LastFailureCode, reason), token);
        }
        root.Close(clock.UtcNow, reason, reason == "unknown_billing" && !AllowsUnsettledHistory);
    }

    public async Task FinishQueryJobAsync(DictionaryAiStageWork work, string? failure, CancellationToken cancellationToken)
    {
        if (!queryWorks.TryGetValue(work.Permit.WorkItemId, out var owned)) return;
        try
        {
            if (bindings.TryGetValue(work.Permit.WorkItemId, out var binding) && binding.Committed) return;
            await using var db = Open();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            var root = await db.DictionaryQueryOperations.SingleAsync(item => item.Id == owned.RootId, cancellationToken);
            var job = await db.DictionaryQueryJobs.SingleAsync(item => item.Id == owned.JobId, cancellationToken);
            failure = SafeQueryFailure(failure ?? "provider_unavailable");
            if (failure == "run_cost_limit") queryAllocation?.Stop();
            foreach (var attempt in await db.DictionaryQueryAttempts.Where(item => item.JobId == job.Id
                && (item.State == DictionaryQueryAttemptState.Prepared || item.State == DictionaryQueryAttemptState.Dispatching)).ToArrayAsync(cancellationToken))
            {
                if (attempt.State == DictionaryQueryAttemptState.Prepared) attempt.CancelBeforeDispatch(clock.UtcNow);
                else if (attempt.State == DictionaryQueryAttemptState.Dispatching)
                { attempt.MarkUnknown("unknown_billing"); SuspendForUnknownCost(); failure = "unknown_billing"; }
            }
            if (job.State == DictionaryQueryJobState.InProgress)
            {
                job.Finish(clock.UtcNow, failure);
                await FinishQueryLeaseAsync(db, work, failure, null, cancellationToken);
                if (job.CandidateId.HasValue && job.Purpose == DictionaryQueryJobPurpose.Core)
                {
                    var candidate = await db.DictionaryQueryCandidates.SingleAsync(item => item.Id == job.CandidateId, cancellationToken);
                    if (candidate.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working)
                        candidate.Fail(failure, failure is "pending_review" or "correction_required", clock.UtcNow);
                }
                if (root.ExecutionState is DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running)
                {
                    if (clock.UtcNow >= root.ExpiresAtUtc || failure is "unknown_billing" or "chain_budget_limit" or "job_cost_limit" or "run_cost_limit")
                        await StopQueryAsync(db, root, failure, cancellationToken);
                    else
                    {
                        root.RecordFailure(failure, clock.UtcNow);
                        if (job.Purpose == DictionaryQueryJobPurpose.Discovery)
                        {
                            root.StopDiscovery(DictionaryQueryDiscoveryState.Failed, failure, clock.UtcNow);
                            if (DictionaryLazyContract.IsCorePage(job.SchemaVersion))
                                foreach (var pending in await db.DictionaryQueryCandidates.Where(c => c.OperationId == root.Id
                                    && (c.State == DictionaryQueryCandidateState.Pending || c.State == DictionaryQueryCandidateState.Working))
                                    .ToArrayAsync(cancellationToken))
                                    pending.Fail(failure, failure is "pending_review" or "correction_required", clock.UtcNow);
                        }
                        if (failure is "pending_review" or "correction_required")
                            root.AdvanceContext(await QueryContextAsync(db, RootRequest(root), cancellationToken), clock.UtcNow);
                    }
                }
            }
            await db.SaveChangesAsync(cancellationToken);
            if (root.ExecutionState is DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running)
            {
                await CompleteQueryMilestonesAsync(db, root, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            owned.Escrow.Dispose();
            queryWorks.Remove(work.Permit.WorkItemId);
            if (bindings.TryGetValue(work.Permit.WorkItemId, out var binding)) binding.Finished = true;
        }
    }

    private Task FinishQueryLeaseAsync(LexiLoopDbContext db, DictionaryAiStageWork work,
        string? failure, Guid? source, CancellationToken token) =>
        db.DictionaryAiWorkItems.Where(item => item.Id == work.Permit.WorkItemId && item.LeaseToken == work.Permit.LeaseToken)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, failure is null ? DictionaryAiWorkStatus.Succeeded : DictionaryAiWorkStatus.Failed)
                .SetProperty(item => item.LastFailureCode, failure).SetProperty(item => item.ProviderSourceId, source)
                .SetProperty(item => item.CompletedAtUtc, clock.UtcNow).SetProperty(item => item.UpdatedAtUtc, clock.UtcNow)
                .SetProperty(item => item.LeaseToken, (Guid?)null).SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null), token);
}
