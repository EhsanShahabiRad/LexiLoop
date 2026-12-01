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

    public async Task<DictionaryAiStageWork?> AcquireQueryJobAsync(CancellationToken cancellationToken)
    {
        RequireQueryAllocation();
        var requestedAtUtc = clock.UtcNow;
        await using var db = Open();
        if (queryGate is null || queryLimiter is null) return null;
        if (!await queryGate.InitializeAsync(db, queryAllocation!, cancellationToken))
        {
            if (!queryAllocation!.IsActive)
            {
                await using var recovery = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
                await LockAsync(db, cancellationToken);
                foreach (var interrupted in await db.DictionaryQueryOperations.Where(item => item.AllocationId == queryAllocation.AllocationId
                    && (item.ExecutionState == DictionaryQueryExecutionState.Queued || item.ExecutionState == DictionaryQueryExecutionState.Running))
                    .ToArrayAsync(cancellationToken))
                    await StopQueryAsync(db, interrupted, "allocation_inactive", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await recovery.CommitAsync(cancellationToken);
            }
            return null;
        }
        var escrow = queryLimiter.ReserveJob();
        if (escrow is null) return null;
        var transferred = false;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            var root = await db.DictionaryQueryOperations.Where(item => item.AllocationId == queryAllocation!.AllocationId
                && item.LimitsVersion == DictionaryQueryCapacity.LimitsVersion
                && (item.ExecutionState == DictionaryQueryExecutionState.Queued || item.ExecutionState == DictionaryQueryExecutionState.Running))
                .OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).FirstOrDefaultAsync(cancellationToken);
            root ??= await AdmitQueuedCoverageAsync(db, requestedAtUtc, cancellationToken);
            if (root is null) return null;
            var now = clock.UtcNow;
            if (now >= root.ExpiresAtUtc)
            {
                await StopQueryAsync(db, root, "deadline_exceeded", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            if (!SameJson(root.ContextJson, await QueryContextAsync(db, RootRequest(root), cancellationToken)))
            {
                await StopQueryAsync(db, root, "context_changed", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            await EnsureQueryIntentsAsync(db, root, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            var jobs = await db.DictionaryQueryJobs.Where(item => item.OperationId == root.Id
                && (item.State == DictionaryQueryJobState.Pending || item.State == DictionaryQueryJobState.WaitingExternal)
                && item.NotBeforeUtc <= now)
                .OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).ToArrayAsync(cancellationToken);
            if (root.FirstUsableAtUtc is null)
                jobs = jobs.OrderBy(item => item.Purpose == DictionaryQueryJobPurpose.Core ? 0 : 1)
                    .ThenBy(item => item.CandidateId.HasValue
                        ? db.DictionaryQueryCandidates.Local.FirstOrDefault(candidate => candidate.Id == item.CandidateId)?.Ordinal ?? 99 : 99)
                    .ThenBy(item => item.Stage == DictionaryAiStage.TranslationCompletion ? 0 : 1).ToArray();
            foreach (var job in jobs)
            {
                if (!escrow.ResizeBeforeDispatch(job.Purpose is DictionaryQueryJobPurpose.Core or DictionaryQueryJobPurpose.Assessment ? 4 : 3))
                    continue;
                if (job.DeadlineAtUtc <= now || job.Purpose == DictionaryQueryJobPurpose.Optional && root.OptionalDeadlineAtUtc <= now)
                {
                    job.Finish(now, "deadline_exceeded");
                    root.RecordFailure("deadline_exceeded", now);
                    continue;
                }
                var activeDiscovery = await db.DictionaryQueryJobs.AnyAsync(item => item.OperationId == root.Id
                    && item.State == DictionaryQueryJobState.InProgress && item.Purpose == DictionaryQueryJobPurpose.Discovery, cancellationToken);
                var activeJobs = await db.DictionaryQueryJobs.AnyAsync(item => item.OperationId == root.Id
                    && item.State == DictionaryQueryJobState.InProgress, cancellationToken);
                if (activeDiscovery || job.Purpose == DictionaryQueryJobPurpose.Discovery && activeJobs) continue;
                var expectedSchema = job.Purpose == DictionaryQueryJobPurpose.Discovery
                    ? DictionaryQueryDiscoveryContract.SchemaVersion : job.Purpose == DictionaryQueryJobPurpose.Assessment
                        ? job.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
                            ? DictionaryCoreCoverageDiagnosticsContract.SchemaVersion : DictionaryAiIdentityContract.CoverageSchema
                        : DictionaryAiIdentityContract.Schema(KindText(job.Stage));
                if (job.SchemaVersion != expectedSchema)
                {
                    job.Finish(now, "invalid_candidate");
                    root.RecordFailure("invalid_candidate", now);
                    continue;
                }
                var candidate = job.CandidateId.HasValue
                    ? await db.DictionaryQueryCandidates.SingleAsync(item => item.Id == job.CandidateId
                        && item.OperationId == root.Id, cancellationToken) : null;
                WordLexeme? owner;
                DictionaryAiLexicalIdentity? effectiveIdentity = null;
                try
                {
                    owner = job.WordLexemeId.HasValue ? await GraphAsync(db, job.WordLexemeId.Value, cancellationToken)
                        : candidate is not null ? await FindQueryCandidateOwnerAsync(db, candidate, root, cancellationToken) : null;
                    if (owner is not null)
                    {
                        candidate ??= await QueryIdentityCandidateAsync(db, root, owner, cancellationToken);
                        effectiveIdentity = await QueryEffectiveIdentityAsync(db, root.Id, owner, candidate, cancellationToken);
                    }
                }
                catch (DictionaryAiProviderException exception)
                {
                    var reason = SafeQueryFailure(exception.ReasonCode);
                    job.Finish(now, reason);
                    if (candidate?.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working)
                        candidate.Fail(reason, true, now);
                    root.RecordFailure(reason, now);
                    continue;
                }
                if (owner is not null && (BlockedCore(owner, root.ReferenceLanguageId)
                    || await CorrectionAdmissionAsync(db, owner.Id, root.ReferenceLanguageId, cancellationToken) is not null))
                {
                    job.Finish(now, "pending_review");
                    if (candidate?.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working)
                        candidate.Fail("pending_review", true, now);
                    root.RecordFailure("pending_review", now);
                    continue;
                }
                if (owner is not null && job.Purpose == DictionaryQueryJobPurpose.Assessment)
                    await TransferUnstartedCoverageAsync(db, owner.Id, root.ReferenceLanguageId, cancellationToken);
                if (owner is not null && (await CoverageConflictAsync(db, owner.Id, null, now, cancellationToken)
                    || await IdentityQueryConflictAsync(db, owner.Id, now, cancellationToken)))
                {
                    job.WaitForExternal();
                    job.Defer(now.AddMilliseconds(250));
                    continue;
                }
                if (job.Purpose == DictionaryQueryJobPurpose.Core && owner is not null
                    && (job.Stage == DictionaryAiStage.SenseInventory && owner.Senses.Count > 0
                        || job.Stage == DictionaryAiStage.TranslationCompletion && CompleteQueryCore(owner, root.ReferenceLanguageId)))
                {
                    candidate!.Bind(owner.Id, now);
                    job.Finish(now);
                    if (job.Stage == DictionaryAiStage.TranslationCompletion)
                    {
                        var found = await QueryMatchesAsync(db, RootRequest(root), cancellationToken);
                        if (found.Any(item => item.Lexeme.Id == owner.Id)) candidate.MarkUsable(now);
                        else candidate.Fail("not_query_bound", false, now);
                        await PublishQueryMatchesAsync(db, root, found, cancellationToken);
                    }
                    continue;
                }
                if (job.Purpose == DictionaryQueryJobPurpose.Assessment && owner is not null
                    && FreshCore(owner, root.ReferenceLanguageId, now))
                {
                    job.Finish(now);
                    continue;
                }
                references.Clear();
                object body;
                try
                {
                    if (job.Purpose == DictionaryQueryJobPurpose.Discovery)
                    {
                        var page = await db.DictionaryQueryPages.SingleAsync(item => item.Id == job.PageId, cancellationToken);
                        var seen = await db.DictionaryQueryCandidates.Where(item => item.OperationId == root.Id)
                            .OrderBy(item => item.Ordinal).ToArrayAsync(cancellationToken);
                        var existing = await QueryExistingDataAsync(db, RootRequest(root), cancellationToken);
                        body = new DictionaryQueryDiscoveryRequest(root.NormalizedQueryText,
                            RootRequest(root).QueryLanguage, "de", "en", "de-verb-v1", page.PageReference, page.PageNumber,
                            Math.Min(4, DictionaryQueryCapacity.MaximumCandidates - seen.Length),
                            DictionaryQueryCapacity.MaximumCandidates - seen.Length,
                            seen.Select(item => new DictionaryAiIdentityExistingLexeme("seen_" + item.Ordinal, item.Lemma,
                                item.PartOfSpeechCode, Kind(item.EntryKind), item.IdentityProfile is null ? null
                                    : new(item.IdentityProfile, item.VariantCode!))).ToArray(), existing);
                        pageContract.ValidateRequest((DictionaryQueryDiscoveryRequest)body);
                        page.Start();
                        root.BeginDiscovery(now);
                    }
                    else if (owner is null && candidate is not null)
                    {
                        body = DictionaryAiIdentityStageRequest.Create(new DictionaryAiSenseInventoryRequest(
                            root.NormalizedQueryText, RootRequest(root).QueryLanguage, "de", "en", "de-verb-v1",
                            new("owner_1", candidate.Lemma, "verb", Kind(candidate.EntryKind), [])),
                            new(candidate.IdentityProfile!, candidate.VariantCode!));
                    }
                    else
                    {
                        if (owner is null) throw new DictionaryAiProviderException("context_changed");
                        body = job.Purpose == DictionaryQueryJobPurpose.Assessment
                            ? BuildQueryCoverageRequest(owner, root.ReferenceLanguageId, effectiveIdentity!, job.SchemaVersion)
                            : DictionaryAiIdentityStageRequest.Create(
                                BuildRequest(RootRequest(root), owner, KindText(job.Stage), root.ReferenceLanguageId), effectiveIdentity!);
                    }
                    if (body is DictionaryAiIdentityStageRequest identityRequest)
                        identityContract.ValidateRequest(identityRequest);
                }
                catch (Exception exception) when (exception is DictionaryAiProviderException or DictionaryAiContractException)
                {
                    var contextReason = exception is DictionaryAiProviderException providerFailure
                        ? providerFailure.ReasonCode : ((DictionaryAiContractException)exception).ReasonCode;
                    var reason = contextReason switch
                    {
                        "context_limit" or "request_limit" or "relation_limit" or "grammar_limit" => "context_limit",
                        "ambiguous_canonical_identity" or "unsupported_identity" => contextReason,
                        _ => "unsupported_profile"
                    };
                    job.Finish(now, reason);
                    if (job.Purpose == DictionaryQueryJobPurpose.Core
                        && candidate?.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working)
                        candidate.Fail(reason, true, now);
                    root.RecordFailure(reason, now);
                    continue;
                }
                var stageName = KindText(job.Stage);
                var lexemeRef = body is DictionaryAiIdentityStageRequest identity ? identity.LexemeRef : null;
                var scope = new DictionaryAiWorkScope(stageName, job.SchemaVersion, root.ProfileVersion,
                    body is DictionaryAiIdentityStageRequest identityBody ? identityBody.QueryText : root.NormalizedQueryText,
                    body is DictionaryAiIdentityStageRequest queryBody ? queryBody.QueryLanguage : RootRequest(root).QueryLanguage,
                    "de", "en", lexemeRef);
                DictionaryComponentState[] states = owner is null ? []
                    : job.Purpose == DictionaryQueryJobPurpose.Assessment
                        ? await EnsureCoverageStatesAsync(db, owner, root.ReferenceLanguageId, cancellationToken)
                        : await EnsureStatesAsync(db, owner, stageName, root.ReferenceLanguageId, cancellationToken);
                if (states.Any(state => state.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected))
                {
                    job.Finish(now, "pending_review");
                    root.RecordFailure("pending_review", now);
                    continue;
                }
                var marker = owner is null ? "" : $":owner:{owner.Id:N}:";
                var key = $"ai:operation:{root.Id:N}:{job.Id:N}{marker}";
                var item = CreateQueryWorkItem(root, job, states, key, owner is not null);
                db.DictionaryAiWorkItems.Add(item);
                await db.SaveChangesAsync(cancellationToken);
                var lease = Guid.NewGuid();
                var context = await QueryJobContextAsync(db, root, job, candidate, owner, body, cancellationToken);
                if (!await QueryStorageFitsAsync(db, context, cancellationToken))
                    throw new DictionaryAiProviderException("retention_capacity");
                job.Acquire(item.Id, context, now, root.ExpiresAtUtc, root.OptionalDeadlineAtUtc);
                root.Start(now);
                await db.DictionaryAiWorkItems.Where(row => row.Id == item.Id).ExecuteUpdateAsync(set =>
                    set.SetProperty(row => row.Status, DictionaryAiWorkStatus.InProgress)
                        .SetProperty(row => row.LeaseToken, lease).SetProperty(row => row.LeaseExpiresAtUtc, now.AddSeconds(120))
                        .SetProperty(row => row.StartedAtUtc, now).SetProperty(row => row.UpdatedAtUtc, now), cancellationToken);
                var work = new DictionaryAiStageWork(scope, new(item.Id, lease, now.AddSeconds(120), job.DeadlineAtUtc!.Value),
                    body, owner?.Id);
                var binding = new Binding(work, owner is null ? "" : Stamp(owner),
                    owner?.ComponentStates.ToDictionary(state => state.Id, state => (state.ContentRevision,
                        state.ReviewStatus, state.CoverageStatus, state.CompletenessProfileVersion, state.ReviewedRevision)) ?? [],
                    states.Select(state => state.Id).ToArray())
                {
                    IdentitySiblingStamp = owner is null ? null : await IdentitySiblingStampAsync(db, owner, cancellationToken),
                    CorrectionBaseSnapshot = owner is null ? null : await CorrectionBaseAsync(db, work, root.ReferenceLanguageId, cancellationToken)
                };
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                bindings.Add(item.Id, binding);
                queryWorks.Add(item.Id, new(root.Id, job.Id, work, escrow));
                transferred = true;
                return work;
            }
            await CompleteQueryMilestonesAsync(db, root, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        finally { if (!transferred) escrow.Dispose(); }
    }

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
