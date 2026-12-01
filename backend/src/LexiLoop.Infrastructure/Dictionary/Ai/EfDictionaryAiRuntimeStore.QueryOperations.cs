using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryQueryOperationStore, IDictionaryQueryObservers
{
    public bool Enabled => queryPolicy?.Enabled == true;
    public IDisposable? TryObserve() => queryGate?.TryObserve();

    private void RequireQueryAllocation(bool operatorRequired = false)
    {
        if (!Enabled || queryAllocation is not { IsActive: true } || queryAllocation.AllocationId == Guid.Empty
            || operatorRequired && !queryAllocation.IsOperator)
            throw new DictionaryAiProviderException("allocation_inactive");
    }

    public async Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request,
        DateTime requestedAtUtc, CancellationToken cancellationToken)
    {
        IReadOnlyList<DictionaryResolutionMatchDto> matches = [];
        var reuseDiscovery = false;
        if (!ValidQueryRequest(request) || requestedAtUtc.Kind != DateTimeKind.Utc || requestedAtUtc > clock.UtcNow)
            return new(QueryContract, "invalid_input", null, [], null, "invalid_input");
        try
        {
            await using var db = Open();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            matches = await QueryMatchesAsync(db, request, cancellationToken);
            RequireQueryAllocation();
            var now = clock.UtcNow;
            if (now >= requestedAtUtc.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds))
                return new(QueryContract, "not_admitted", null, matches, null, "deadline_exceeded");
            var (learning, reference) = await LanguagesAsync(db, cancellationToken);
            if (matches.Count != 0)
            {
                var allPendingReview = true;
                foreach (var ownerId in matches.Select(match => match.Lexeme.Id).Distinct())
                    if (!await HasPendingUncertaintyAsync(db, ownerId, reference, cancellationToken))
                    { allPendingReview = false; break; }
                if (allPendingReview)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return new(QueryContract, "not_admitted", null, matches, null, "pending_review");
                }
            }
            var queryLanguage = request.QueryLanguage == "de" ? learning : reference;
            var context = await QueryContextAsync(db, request, cancellationToken);
            var prior = await db.DictionaryQueryOperations.Where(item => item.NormalizedQueryText == request.Text
                && item.QueryLanguageId == queryLanguage && item.LearningLanguageId == learning
                && item.ReferenceLanguageId == reference && item.ContractVersion == QueryContract)
                .OrderByDescending(item => item.CreatedAtUtc).ToArrayAsync(cancellationToken);
            var reusable = prior.FirstOrDefault(item => item.LimitsVersion == DictionaryQueryCapacity.LimitsVersion
                && SameJson(item.ContextJson, context)
                && (item.ExecutionState is DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running
                    && item.ExpiresAtUtc > now
                    || item.DiscoveryState == DictionaryQueryDiscoveryState.Limited
                    || item.NextDiscoveryReviewAtUtc > now
                    || item.LastFailureCode != null && item.ClosedAtUtc > now.AddMinutes(-15)));
            if (reusable is not null)
            {
                var due = reusable.ExecutionState == DictionaryQueryExecutionState.Closed
                    && reusable.NextDiscoveryReviewAtUtc > now
                    && (await EligibleQueryAssessmentIdsAsync(db, reference, matches, cancellationToken, reusable.Id)).Count > 0;
                if (!due)
                    return new(QueryContract, "reused", reusable.Id, matches,
                        await QueryProgressAsync(db, reusable, matches.Count, null, cancellationToken), reusable.LastFailureCode);
                reuseDiscovery = true;
            }
            if (prior.Any(item => item.AllocationId == queryAllocation!.AllocationId
                && item.LastFailureCode is "unknown_billing" or "chain_budget_limit" or "job_cost_limit" or "run_cost_limit"))
                return new(QueryContract, "not_admitted", null, matches, null, "allocation_inactive");
            if (queryGate is null || !queryGate.Ready)
                return new(QueryContract, "not_admitted", null, matches, null, "provider_suspended");
            var active = await db.DictionaryQueryOperations.Where(item =>
                item.ExecutionState == DictionaryQueryExecutionState.Queued
                || item.ExecutionState == DictionaryQueryExecutionState.Running).ToArrayAsync(cancellationToken);
            foreach (var expired in active.Where(item => item.ExpiresAtUtc <= now))
                await StopQueryAsync(db, expired, "deadline_exceeded", cancellationToken);
            if (active.Any(item => item.ExpiresAtUtc > now))
                return new(QueryContract, "not_admitted", null, matches, null, "queue_capacity");
            if (await db.DictionaryQueryOperations.CountAsync(cancellationToken) >= 100
                || matches.Count > 4096 || await db.DictionaryQueryResults.CountAsync(cancellationToken) + matches.Count > 100000
                || !await QueryStorageFitsAsync(db, context, cancellationToken))
                return new(QueryContract, "not_admitted", null, matches, null, "retention_capacity");
            if (!reuseDiscovery)
            {
                var existing = await QueryExistingDataAsync(db, request, cancellationToken);
                pageContract.ValidateRequest(new(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                    "page_1", 1, 4, DictionaryQueryCapacity.MaximumCandidates, [], existing));
            }
            var root = new DictionaryQueryOperation(request.Text, queryLanguage, learning, reference,
                queryAllocation!.AllocationId, context, requestedAtUtc, clock.UtcNow);
            db.DictionaryQueryOperations.Add(root);
            await PublishQueryMatchesAsync(db, root, matches, cancellationToken);
            if (reuseDiscovery) root.SkipDiscovery(clock.UtcNow);
            else if (!await AddQueryPageAsync(db, root, 1, cancellationToken))
                throw new DictionaryAiProviderException("queue_capacity");
            await AddEligibleQueryAssessmentsAsync(db, root, matches, cancellationToken);
            var finalContext = await QueryContextAsync(db, request, cancellationToken);
            if (!await QueryStorageFitsAsync(db, finalContext, cancellationToken,
                db.Entry(root).State == EntityState.Added ? null : root.ContextJson))
                throw new DictionaryAiProviderException("retention_capacity");
            root.AdvanceContext(finalContext, clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(QueryContract, "admitted", root.Id, matches,
                await QueryProgressAsync(db, root, matches.Count, null, cancellationToken), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is DictionaryAiProviderException or DictionaryAiContractException
            or DictionaryResolutionUnavailableException or DbUpdateException || FindDatabaseException(exception) is not null)
        {
            return new(QueryContract, "not_admitted", null, matches, null,
                exception is DictionaryAiProviderException safe ? SafeQueryFailure(safe.ReasonCode) : "persistence_unavailable");
        }
    }

    public async Task<DictionaryQueryReadResult> ReadAsync(Guid operationId,
        DictionaryQueryResultCursor? cursor, CancellationToken cancellationToken)
    {
        try { return await ReadQueryCoreAsync(operationId, cursor, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is DictionaryAiProviderException or DictionaryResolutionUnavailableException
            or DbUpdateException || FindDatabaseException(exception) is not null)
        {
            return new("unavailable", null, [], null, null, "persistence_unavailable");
        }
    }

    private async Task<DictionaryQueryReadResult> ReadQueryCoreAsync(Guid operationId,
        DictionaryQueryResultCursor? cursor, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty || cursor is not null && (cursor.OperationId != operationId
            || cursor.PageSize is < 1 or > 64 || cursor.AfterOrdinal is < 0 or > 4096 || cursor.MembershipWatermark < 0))
            return new("invalid_cursor", null, [], null, null, "cursor_invalid");
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var root = await db.DictionaryQueryOperations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == operationId && item.ContractVersion == QueryContract, cancellationToken);
        if (root is null || queryAllocation is null) return new("not_found", null, [], null, null, null);
        var matches = await QueryMatchesAsync(db, RootRequest(root), cancellationToken);
        if (cursor?.MembershipWatermark > root.ResultRevision || cursor?.AfterOrdinal > root.LastResultOrdinal)
            return new("invalid_cursor", null, [], null, null, "cursor_invalid");
        var progress = await QueryProgressAsync(db, root, matches.Count, cursor, cancellationToken);
        string context;
        try { context = await QueryContextAsync(db, RootRequest(root), cancellationToken); }
        catch (DictionaryAiProviderException exception) when (exception.ReasonCode == "context_limit")
        { return new("unavailable", progress, matches, null, null, "context_limit"); }
        if (root.LimitsVersion != DictionaryQueryCapacity.LimitsVersion || !SameJson(root.ContextJson, context))
            return new("snapshot_stale", progress, matches, null, null, "context_changed");
        var watermark = cursor?.MembershipWatermark ?? root.ResultRevision;
        var after = cursor?.AfterOrdinal ?? 0;
        var size = cursor?.PageSize ?? 16;
        var members = await db.DictionaryQueryResults.AsNoTracking()
            .Where(item => item.OperationId == root.Id && item.VisibleRevision <= watermark && item.Ordinal > after)
            .OrderBy(item => item.Ordinal).Take(size + 1).ToArrayAsync(cancellationToken);
        var page = members.Take(size).ToArray();
        var ids = page.Select(item => item.WordLexemeId).ToHashSet();
        var byId = matches.ToDictionary(item => item.Lexeme.Id);
        if (ids.Any(id => !byId.ContainsKey(id)))
            return new("snapshot_stale", progress, matches, null, null, "context_changed");
        return new("page_ready", progress, page.Select(item => byId[item.WordLexemeId]).ToArray(), watermark,
            members.Length > size ? new(root.Id, watermark, page[^1].Ordinal, size) : null, null);
    }

    public async Task RequestOptionalAsync(Guid operationId, IReadOnlyList<string> stages, CancellationToken cancellationToken)
    {
        RequireQueryAllocation(true);
        if (stages is null || stages.Count is < 1 or > 3 || stages.Distinct(StringComparer.Ordinal).Count() != stages.Count
            || stages.Any(stage => stage is not ("grammar_morphology" or "lexical_relations" or "pronunciation")))
            throw new DictionaryAiProviderException("invalid_input");
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockAsync(db, cancellationToken);
        var root = await OwnedQueryRootAsync(db, operationId, cancellationToken);
        if (root.LimitsVersion != DictionaryQueryCapacity.LimitsVersion
            || !SameJson(root.ContextJson, await QueryContextAsync(db, RootRequest(root), cancellationToken)))
            throw new DictionaryAiProviderException("context_changed");
        if (await db.DictionaryQueryOperations.AnyAsync(item => item.Id != root.Id
            && (item.ExecutionState == DictionaryQueryExecutionState.Queued || item.ExecutionState == DictionaryQueryExecutionState.Running), cancellationToken))
            throw new DictionaryAiProviderException("queue_capacity");
        root.RequestOptional(clock.UtcNow);
        var candidates = await db.DictionaryQueryCandidates.Where(item => item.OperationId == root.Id
            && item.State == DictionaryQueryCandidateState.Usable).OrderBy(item => item.WordLexemeId).ToArrayAsync(cancellationToken);
        foreach (var candidate in candidates)
        {
            var owner = await GraphAsync(db, candidate.WordLexemeId!.Value, cancellationToken)
                ?? throw new DictionaryAiProviderException("context_changed");
            await QueryEffectiveIdentityAsync(db, root.Id, owner, candidate, cancellationToken);
            foreach (var stage in stages)
                if (!await AddQueryJobAsync(db, root, DictionaryQueryJobPurpose.Optional, Stage(stage),
                    DictionaryAiIdentityContract.Schema(stage), null, candidate.Id, owner.Id, cancellationToken))
                    throw new DictionaryAiProviderException("queue_capacity");
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CancelAsync(Guid operationId, CancellationToken cancellationToken)
    {
        RequireQueryAllocation(true);
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockAsync(db, cancellationToken);
        var root = await OwnedQueryRootAsync(db, operationId, cancellationToken);
        await StopQueryAsync(db, root, "cancelled", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<DictionaryQueryOperation> OwnedQueryRootAsync(LexiLoopDbContext db, Guid id, CancellationToken token) =>
        await db.DictionaryQueryOperations.SingleOrDefaultAsync(item => item.Id == id
            && item.AllocationId == queryAllocation!.AllocationId && item.ContractVersion == QueryContract, token)
        ?? throw new DictionaryAiProviderException("allocation_inactive");

    private async Task PublishQueryMatchesAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken token)
    {
        var known = (await db.DictionaryQueryResults.Where(item => item.OperationId == root.Id)
            .Select(item => item.WordLexemeId).ToArrayAsync(token))
            .Concat(db.DictionaryQueryResults.Local.Where(item => item.OperationId == root.Id).Select(item => item.WordLexemeId)).ToHashSet();
        var additions = matches.Where(item => !known.Contains(item.Lexeme.Id)).ToArray();
        if (root.LastResultOrdinal + additions.Length > 4096
            || await db.DictionaryQueryResults.CountAsync(token) + db.DictionaryQueryResults.Local.Count(item =>
                db.Entry(item).State == EntityState.Added) + additions.Length > 100000)
            throw new DictionaryAiProviderException("retention_capacity");
        foreach (var match in additions)
        {
            var member = root.PublishMember(clock.UtcNow);
            db.DictionaryQueryResults.Add(new(root.Id, match.Lexeme.Id, member.Ordinal, member.Revision, clock.UtcNow));
        }
    }

    private async Task<DictionaryQueryProgress> QueryProgressAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        int available, DictionaryQueryResultCursor? cursor, CancellationToken token)
    {
        var candidates = await db.DictionaryQueryCandidates.AsNoTracking().Where(item => item.OperationId == root.Id).ToArrayAsync(token);
        var attempts = await db.DictionaryQueryAttempts.AsNoTracking().Where(item => item.OperationId == root.Id).ToArrayAsync(token);
        var reserved = attempts.Where(item => item.State is DictionaryQueryAttemptState.Prepared
            or DictionaryQueryAttemptState.Dispatching or DictionaryQueryAttemptState.Unknown).Sum(item => item.ReservedUsd);
        var settled = attempts.Sum(item => item.ActualUsd ?? 0);
        var unknown = attempts.Where(item => item.State == DictionaryQueryAttemptState.Unknown).Sum(item => item.ReservedUsd);
        var supported = candidates.Where(item => item.PartOfSpeechCode == "verb").ToArray();
        var ready = root.CoreCompletedAtUtc.HasValue && root.DiscoveryState == DictionaryQueryDiscoveryState.Exhausted
            && root.LastFailureCode is not ("pending_review" or "correction_required" or "context_changed")
            && supported.Length > 0 && supported.All(item => item.State == DictionaryQueryCandidateState.Usable);
        return new(root.Id, root.ContractVersion, root.NormalizedQueryText,
            root.QueryLanguageId == root.LearningLanguageId ? "de" : "en", "de", "en", root.ProfileVersion,
            KindText(root.ExecutionState), KindText(root.DiscoveryState),
            root.DiscoveryState == DictionaryQueryDiscoveryState.NotRequested ? "not_requested" : ready ? "ready" : root.LastFailureCode is "pending_review" or "correction_required" ? "blocked" : supported.Any(item => item.State is DictionaryQueryCandidateState.Blocked or DictionaryQueryCandidateState.Failed)
                ? "blocked" : supported.Any(item => item.State == DictionaryQueryCandidateState.Usable) ? "partial" : "pending",
            root.ResultRevision, root.LastResultOrdinal, available, candidates.Length, supported.Length,
            candidates.Count(item => item.State == DictionaryQueryCandidateState.Unsupported),
            candidates.Count(item => item.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working),
            candidates.Count(item => item.State == DictionaryQueryCandidateState.Blocked),
            candidates.Count(item => item.State == DictionaryQueryCandidateState.Failed),
            root.RequestedAtUtc, root.CreatedAtUtc, root.ExpiresAtUtc, root.FirstUsableAtUtc,
            root.DiscoveryCompletedAtUtc, root.CoreCompletedAtUtc, root.OptionalRequestedAtUtc,
            root.OptionalDeadlineAtUtc, root.OptionalCompletedAtUtc, root.LastFailureCode,
            new(reserved, settled, unknown, Math.Max(0, 0.10m - reserved - settled), queryAllocation?.IsActive != true),
            cursor is not null && root.ResultRevision > cursor.MembershipWatermark);
    }

    private static bool ValidQueryRequest(DictionaryResolutionRequest? request)
    {
        try
        {
            return request is not null && request.LearningLanguage == "de" && request.ReferenceLanguage == "en"
                && request.QueryLanguage is "de" or "en" && request.Text is { Length: > 0 and <= 256 }
                && request.Text == Word.Normalize(request.Text) && !request.Text.Any(char.IsControl)
                && new System.Text.UTF8Encoding(false, true).GetByteCount(request.Text) <= 1024;
        }
        catch (ArgumentException) { return false; }
    }

    private static string SafeQueryFailure(string reason) => reason switch
    {
        "allocation_inactive" or "provider_suspended" or "queue_capacity" or "retention_capacity" or "context_changed"
            or "context_limit" or "work_not_owned" or "pending_review" or "correction_required" or "unsupported_identity"
            or "ambiguous_canonical_identity" or "unsupported_profile" or "deadline_exceeded" or "cancelled"
            or "chain_budget_limit" or "job_cost_limit" or "run_cost_limit" or "usage_mismatch" or "unknown_billing"
            or "invalid_candidate" or "not_query_bound" or "non_advancing_page"
            or "no_supported_result" or "provider_refusal" or "invalid_input" or "persistence_unavailable" => reason,
        "insufficient_confidence" or "not_found" => "no_supported_result",
        "invalid_stage_input" => "invalid_input",
        "component_blocked" => "pending_review",
        _ => "provider_unavailable"
    };
}
