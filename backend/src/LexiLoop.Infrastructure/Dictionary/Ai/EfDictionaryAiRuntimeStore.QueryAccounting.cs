using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryQueryWorkJournal
{
    private bool AllowsUnsettledHistory => DevelopmentDictionaryAi.AllowsUnsettledHistory(queryAllocation, queryPolicy);
    private void SuspendForUnknownCost()
    {
        if (!AllowsUnsettledHistory) queryAllocation?.Stop();
    }
    public bool RequiresQueryWork => Enabled;
    public bool OwnsQueryWork(DictionaryAiWorkScope scope) =>
        queryWorks.Values.Any(item => item.Work.Scope == scope);

    private QueryOwnedWork QueryWork(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit) =>
        queryWorks.TryGetValue(permit.WorkItemId, out var owned) && owned.Work.Scope == scope
            && owned.Work.Permit.LeaseToken == permit.LeaseToken ? owned
            : throw new DictionaryAiProviderException("work_not_owned");

    private async Task<(DictionaryQueryOperation Root, DictionaryQueryJob Job)> ValidateQueryWorkAsync(
        LexiLoopDbContext db, QueryOwnedWork owned, CancellationToken token)
    {
        if (DictionaryLazyContract.IsLazy(owned.Work.Scope.SchemaVersion)
            || owned.Work.Request is DictionaryAiPronunciationRequest)
            return await ValidateLazyWorkAsync(db, owned, token);
        RequireQueryAllocation();
        if (queryGate?.Ready != true) throw new DictionaryAiProviderException("provider_suspended");
        var root = await OwnedQueryRootAsync(db, owned.RootId, token);
        var job = await db.DictionaryQueryJobs.SingleAsync(item => item.Id == owned.JobId && item.OperationId == root.Id, token);
        if (root.LimitsVersion != DictionaryQueryCapacity.LimitsVersion
            || root.ExecutionState is not (DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running)
            || clock.UtcNow >= root.ExpiresAtUtc || job.State != DictionaryQueryJobState.InProgress
            || job.WorkItemId != owned.Work.Permit.WorkItemId || job.SchemaVersion != owned.Work.Scope.SchemaVersion
            || KindText(job.Stage) != owned.Work.Scope.Stage || job.DeadlineAtUtc <= clock.UtcNow
            || !await OwnedAsync(db, owned.Work, token))
            throw new DictionaryAiProviderException("work_not_owned");
        if (!SameJson(root.ContextJson, await QueryContextAsync(db, RootRequest(root), token)))
            throw new DictionaryAiProviderException("context_changed");
        using var context = JsonDocument.Parse(job.ContextJson!);
        if (context.RootElement.GetProperty("schemaVersion").GetString() != "lexiloop-query-job-context-v3")
            throw new DictionaryAiProviderException("context_changed");
        references.Clear();
        foreach (var reference in context.RootElement.GetProperty("binding").GetProperty("referenceMap").EnumerateArray())
            references.Add(reference.GetProperty("entityId").GetGuid(), reference.GetProperty("reference").GetString()!);
        var candidate = job.CandidateId.HasValue
            ? await db.DictionaryQueryCandidates.SingleAsync(item => item.Id == job.CandidateId
                && item.OperationId == root.Id, token) : null;
        var owner = owned.Work.LexemeId.HasValue ? await GraphAsync(db, owned.Work.LexemeId.Value, token) : null;
        if (owner is null && candidate is not null
            && await FindQueryCandidateOwnerAsync(db, candidate, root, token) is not null)
            throw new DictionaryAiProviderException("context_changed");
        if (owner is not null && (BlockedCore(owner, root.ReferenceLanguageId)
            || await CorrectionAdmissionAsync(db, owner.Id, root.ReferenceLanguageId, token) is not null))
            throw new DictionaryAiProviderException("pending_review");
        object request = owned.Work.Request;
        if (owner is not null)
        {
            candidate ??= await QueryIdentityCandidateAsync(db, root, owner, token);
            var identity = await QueryEffectiveIdentityAsync(db, root.Id, owner, candidate, token);
            request = job.Purpose == DictionaryQueryJobPurpose.Assessment
                ? BuildQueryCoverageRequest(owner, root.ReferenceLanguageId, identity, job.SchemaVersion)
                : DictionaryAiIdentityStageRequest.Create(
                    BuildRequest(RootRequest(root), owner, KindText(job.Stage), root.ReferenceLanguageId), identity);
        }
        else if (request is DictionaryQueryDiscoveryRequest page)
        {
            var seen = await db.DictionaryQueryCandidates.Where(item => item.OperationId == root.Id)
                .OrderBy(item => item.Ordinal).ToArrayAsync(token);
            var existing = await QueryExistingDataAsync(db, RootRequest(root), token);
            request = page with
            {
                SeenCandidates = seen.Select(item => new DictionaryAiIdentityExistingLexeme("seen_" + item.Ordinal,
                    item.Lemma, item.PartOfSpeechCode, Kind(item.EntryKind),
                    item.IdentityProfile is null ? null : new(item.IdentityProfile, item.VariantCode!))).ToArray(),
                ExistingData = existing,
                RemainingCandidateSlots = DictionaryQueryCapacity.MaximumCandidates - seen.Length,
                MaxCandidates = Math.Min(4, DictionaryQueryCapacity.MaximumCandidates - seen.Length)
            };
        }
        var fresh = await QueryJobContextAsync(db, root, job, candidate, owner, request, token);
        if (!SameJson(WithoutCoreQuality(job.ContextJson!), fresh))
            throw new DictionaryAiProviderException("context_changed");
        return (root, job);
    }

    private async ValueTask<DictionaryAiWorkPermit?> QueryPermitAsync(DictionaryAiWorkScope scope, CancellationToken token)
    {
        var owned = queryWorks.Values.SingleOrDefault(item => item.Work.Scope == scope);
        if (owned is null) return null;
        try
        {
            await using var db = Open();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            await LockAsync(db, token);
            await ValidateQueryWorkAsync(db, owned, token);
            var expiry = clock.UtcNow.AddSeconds(120);
            await db.DictionaryAiWorkItems.Where(item => item.Id == owned.Work.Permit.WorkItemId
                && item.LeaseToken == owned.Work.Permit.LeaseToken)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.LeaseExpiresAtUtc, expiry)
                    .SetProperty(item => item.UpdatedAtUtc, clock.UtcNow), token);
            await tx.CommitAsync(token);
            return owned.Work.Permit with { LeaseExpiresAtUtc = expiry };
        }
        catch (DictionaryAiProviderException) { return null; }
    }

    private static async Task EnsureQueryAttemptCapacityAsync(
        LexiLoopDbContext db, DictionaryQueryOperation root, CancellationToken token)
    {
        if (await db.DictionaryQueryAttempts.CountAsync(item => item.OperationId == root.Id, token)
            >= DictionaryQueryCapacity.MaximumRetainedAttempts)
            throw new DictionaryAiProviderException("retention_capacity");
    }

    public async Task<Guid> PrepareCountAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken token)
    {
        var owned = QueryWork(scope, permit);
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var (root, job) = await ValidateQueryWorkAsync(db, owned, token);
        if (job.Purpose is DictionaryQueryJobPurpose.Core or DictionaryQueryJobPurpose.Assessment
            && (await db.Database.GetPendingMigrationsAsync(token)).Any(item => item.EndsWith("_AllowCoreQualitySecondCount", StringComparison.Ordinal)))
            throw new DictionaryAiProviderException("persistence_unavailable");
        var number = await db.DictionaryQueryAttempts.CountAsync(item => item.JobId == job.Id
            && item.RequestKind == DictionaryQueryRequestKind.InputCount, token) + 1;
        var quality = QualityPrepared(job);
        if (number > 2 || number == 2 && (!quality || !await db.DictionaryQueryAttempts.AnyAsync(item => item.JobId == job.Id
            && item.RequestKind == DictionaryQueryRequestKind.Generation && item.AttemptNumber == 1
            && item.State == DictionaryQueryAttemptState.Settled, token)) || number == 1 && quality)
            throw new DictionaryAiProviderException("work_not_owned");
        await EnsureQueryAttemptCapacityAsync(db, root, token);
        var attempt = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount,
            number, null, null, 0, 0, OpenAiDictionaryPolicy.ModelFor(scope.SchemaVersion, quality, models).Model,
            quality ? DictionaryAiCoreQualityContract.LimitsFor(scope.SchemaVersion) : DictionaryQueryDiscoveryContract.LimitsVersion, clock.UtcNow);
        db.DictionaryQueryAttempts.Add(attempt);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return attempt.Id;
    }

    public async Task SettleCountAsync(Guid attemptId, int inputTokens, CancellationToken token)
    {
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var attempt = await OwnedAttemptAsync(db, attemptId, token);
        attempt.SettleCount(inputTokens, clock.UtcNow);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
    }

    public async Task<Guid> PrepareGenerationAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit,
        Guid countAttemptId, int inputTokens, int maximumOutputTokens, CancellationToken token)
    {
        var owned = QueryWork(scope, permit);
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var (root, job) = await ValidateQueryWorkAsync(db, owned, token);
        var count = await OwnedAttemptAsync(db, countAttemptId, token);
        if (count.JobId != job.Id || count.RequestKind != DictionaryQueryRequestKind.InputCount
            || count.State != DictionaryQueryAttemptState.Settled || count.CountedInputTokens != inputTokens
            || maximumOutputTokens != OpenAiDictionaryPolicy.StageLimits(scope.Stage, scope.SchemaVersion, QualityPrepared(job), models).MaxOutputTokens)
            throw new DictionaryAiProviderException("usage_mismatch");
        var number = await db.DictionaryQueryAttempts.CountAsync(item => item.JobId == job.Id
            && item.RequestKind == DictionaryQueryRequestKind.Generation, token) + 1;
        var quality = QualityPrepared(job);
        if (number > 2 || quality && (number != 2 || count.AttemptNumber != 2)
            || !quality && count.AttemptNumber != 1) throw new DictionaryAiProviderException("work_not_owned");
        var profile = OpenAiDictionaryPolicy.ModelFor(scope.SchemaVersion, quality, models);
        if (count.ModelCode != profile.Model) throw new DictionaryAiProviderException("model_mismatch");
        var usd = Math.Ceiling(profile.Reservation(inputTokens, maximumOutputTokens) * 100000000m) / 100000000m;
        await CheckQueryBudgetAsync(db, root, job, usd, inputTokens, maximumOutputTokens, token);
        await EnsureQueryAttemptCapacityAsync(db, root, token);
        var attempt = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.Generation,
            number, count.Id, inputTokens, maximumOutputTokens, usd, profile.Model,
            quality ? DictionaryAiCoreQualityContract.LimitsFor(scope.SchemaVersion) : DictionaryQueryDiscoveryContract.LimitsVersion, clock.UtcNow);
        db.DictionaryQueryAttempts.Add(attempt);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return attempt.Id;
    }

    public async Task<IDisposable> DispatchAsync(Guid attemptId, CancellationToken token)
    {
        var dispatching = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            RequireQueryAllocation();
            QueryOwnedWork owned;
            await using (var db = Open())
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
                await LockAsync(db, token);
                var attempt = await OwnedAttemptAsync(db, attemptId, token);
                owned = queryWorks.Values.Single(item => item.JobId == attempt.JobId);
                await ValidateQueryWorkAsync(db, owned, token);
                if (attempt.State == DictionaryQueryAttemptState.Prepared) attempt.Dispatch(clock.UtcNow);
                else if (attempt.State != DictionaryQueryAttemptState.Dispatching || !dispatching)
                    throw new DictionaryAiProviderException("work_not_owned");
                await db.SaveChangesAsync(token);
                await tx.CommitAsync(token);
                dispatching = true;
            }
            RequireQueryAllocation();
            if (clock.UtcNow >= owned.Work.Permit.DeadlineUtc) throw new DictionaryAiProviderException("deadline_exceeded");
            try { return owned.Escrow.Enter(); }
            catch (DictionaryAiProviderException exception) when (exception.ReasonCode == "rate_limit")
            { await Task.Delay(25, token); }
        }
    }

    public Task SettleGenerationAsync(Guid attemptId, int inputTokens, int outputTokens,
        int reasoningTokens, decimal actualUsd, CancellationToken token)
        => SettleGenerationWithCacheAsync(attemptId, inputTokens, outputTokens, reasoningTokens,
            actualUsd, DictionaryAiCacheUsage.None, token);

    private static OpenAiDictionaryModelProfile RecordedModelProfile(DictionaryQueryAttempt attempt, DictionaryQueryJob job)
    {
        try
        {
            if (job.ContextJson is null) return OpenAiDictionaryPolicy.Profile(attempt.ModelCode);
            using var context = JsonDocument.Parse(job.ContextJson);
            if (context.RootElement.TryGetProperty("providerPolicy", out var policy))
            {
                var profile = policy.GetProperty(attempt.AttemptNumber == 2 ? "verification" : "generation")
                    .Deserialize<OpenAiDictionaryModelProfile>(Json);
                if (profile is null || profile.Model != attempt.ModelCode
                    || profile.InputUsdPerToken <= 0 || profile.OutputUsdPerToken <= 0)
                    throw new DictionaryAiProviderException("usage_mismatch");
                return profile;
            }
            return OpenAiDictionaryPolicy.Profile(attempt.ModelCode);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new DictionaryAiProviderException("usage_mismatch");
        }
    }

    public async Task UnknownAsync(Guid attemptId, CancellationToken token)
    {
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var attempt = await OwnedAttemptAsync(db, attemptId, token);
        if (attempt.State == DictionaryQueryAttemptState.Prepared) attempt.CancelBeforeDispatch(clock.UtcNow);
        else if (attempt.State == DictionaryQueryAttemptState.Dispatching)
        {
            attempt.MarkUnknown("unknown_billing");
            SuspendForUnknownCost();
            var root = await db.DictionaryQueryOperations.SingleAsync(item => item.Id == attempt.OperationId, token);
            await StopQueryAsync(db, root, "unknown_billing", token);
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
    }

    private async Task<DictionaryQueryAttempt> OwnedAttemptAsync(LexiLoopDbContext db, Guid id, CancellationToken token)
    {
        var attempt = await db.DictionaryQueryAttempts.SingleAsync(item => item.Id == id, token);
        if (!queryWorks.Values.Any(item => item.JobId == attempt.JobId && item.RootId == attempt.OperationId))
            throw new DictionaryAiProviderException("work_not_owned");
        return attempt;
    }

    private async Task CheckQueryBudgetAsync(LexiLoopDbContext db, DictionaryQueryOperation root, DictionaryQueryJob job,
        decimal usd, int input, int output, CancellationToken token)
    {
        var roots = await db.DictionaryQueryOperations.Where(item => item.AllocationId == root.AllocationId).ToArrayAsync(token);
        var rootIds = roots.Select(item => item.Id).ToArray();
        var jobs = await db.DictionaryQueryJobs.Where(item => rootIds.Contains(item.OperationId)).ToArrayAsync(token);
        var candidates = await db.DictionaryQueryCandidates.Where(item => rootIds.Contains(item.OperationId)).ToDictionaryAsync(item => item.Id, token);
        var attempts = await db.DictionaryQueryAttempts.Where(item => rootIds.Contains(item.OperationId)
            && item.RequestKind == DictionaryQueryRequestKind.Generation && item.State != DictionaryQueryAttemptState.Cancelled).ToArrayAsync(token);
        if (!AllowsUnsettledHistory && attempts.Any(item => item.State == DictionaryQueryAttemptState.Unknown))
        {
            queryAllocation?.Stop();
            throw new DictionaryAiProviderException("unknown_billing");
        }
        decimal Cost(DictionaryQueryAttempt item) => item.ActualUsd ?? item.ReservedUsd;
        int Input(DictionaryQueryAttempt item) => item.ActualInputTokens ?? item.ReservedInputTokens;
        int Output(DictionaryQueryAttempt item) => item.ActualOutputTokens ?? item.ReservedOutputTokens;
        var rootsById = roots.ToDictionary(item => item.Id);
        var chargedJobIds = attempts.Select(item => item.JobId).Append(job.Id).ToHashSet();
        var historicalChains = new Dictionary<Guid, string?>();
        foreach (var historicalJob in jobs)
        {
            DictionaryQueryCandidate? candidate = null;
            if (historicalJob.CandidateId.HasValue)
                candidates.TryGetValue(historicalJob.CandidateId.Value, out candidate);
            else if (historicalJob.WordLexemeId.HasValue)
                candidate = candidates.Values.FirstOrDefault(c => c.WordLexemeId == historicalJob.WordLexemeId);
            historicalChains.Add(historicalJob.Id, HistoricalQueryChain(historicalJob,
                rootsById[historicalJob.OperationId], candidate, chargedJobIds.Contains(historicalJob.Id)));
        }
        if (chargedJobIds.Any(id => !historicalChains.ContainsKey(id)))
            throw new DictionaryAiProviderException("usage_mismatch");
        string? Chain(DictionaryQueryJob item) => historicalChains[item.Id];
        var sameQueryRoots = roots.Where(item => item.NormalizedQueryText == root.NormalizedQueryText
            && item.QueryLanguageId == root.QueryLanguageId && item.LearningLanguageId == root.LearningLanguageId
            && item.ReferenceLanguageId == root.ReferenceLanguageId && item.ContractVersion == root.ContractVersion)
            .Select(item => item.Id).ToHashSet();
        if (queryPolicy?.EnforceCostLimits != false
            && attempts.Where(item => sameQueryRoots.Contains(item.OperationId)).Sum(Cost) + usd > 0.10m)
            throw new DictionaryAiProviderException("job_cost_limit");
        // Resolution and compact content are discovery-shaped jobs. Link their retained charges to
        // committed owners as soon as binding is known, including aliases in other roots.
        foreach (var ownerId in candidates.Values.Where(c => c.OperationId == root.Id && c.WordLexemeId.HasValue)
            .Select(c => c.WordLexemeId!.Value).Distinct())
        {
            var linkedRoots = candidates.Values.Where(c => c.WordLexemeId == ownerId).Select(c => c.OperationId).ToHashSet();
            var linkedJobs = jobs.Where(j => j.WordLexemeId == ownerId
                || j.Purpose == DictionaryQueryJobPurpose.Discovery && linkedRoots.Contains(j.OperationId)).Select(j => j.Id).ToHashSet();
            var retained = attempts.Where(a => linkedJobs.Contains(a.JobId)).ToArray();
            if (queryPolicy?.EnforceCostLimits != false && retained.Sum(Cost) + usd > 0.05m
                || retained.Sum(Input) + input > 49152 || retained.Sum(Output) + output > 65536)
                throw new DictionaryAiProviderException("chain_budget_limit");
        }
        var currentChain = Chain(job);
        var chains = currentChain is null ? jobs.Where(item => item.OperationId == root.Id).Select(Chain).Where(value => value is not null).Distinct().ToArray() : [currentChain];
        if (chains.Length == 0) chains = ["discovery"];
        foreach (var chain in chains)
        {
            var ownerJobs = jobs.Where(item => Chain(item) == chain).ToArray();
            var chargedRoots = ownerJobs.Select(item => item.OperationId).Append(root.Id).ToHashSet();
            var ownerIds = ownerJobs.Where(j => j.WordLexemeId.HasValue).Select(j => j.WordLexemeId!.Value).ToHashSet();
            foreach (var boundRoot in candidates.Values.Where(c => c.WordLexemeId.HasValue && ownerIds.Contains(c.WordLexemeId.Value)))
                chargedRoots.Add(boundRoot.OperationId);
            var selected = jobs.Where(item => Chain(item) == chain
                || item.Purpose == DictionaryQueryJobPurpose.Discovery && chargedRoots.Contains(item.OperationId))
                .Select(item => item.Id).ToHashSet();
            var prior = attempts.Where(item => selected.Contains(item.JobId)).ToArray();
            if (queryPolicy?.EnforceCostLimits != false && prior.Sum(Cost) + usd > 0.05m
                || prior.Sum(Input) + input > 49152 || prior.Sum(Output) + output > 65536)
                throw new DictionaryAiProviderException("chain_budget_limit");
        }
    }

    private static string? HistoricalQueryChain(DictionaryQueryJob job, DictionaryQueryOperation root,
        DictionaryQueryCandidate? candidate, bool chargeable)
    {
        static string Identity(string lemma, string partOfSpeech, LexicalEntryKind kind, string? profile, string? variant) =>
            JsonSerializer.Serialize(new { Lemma = lemma, PartOfSpeechCode = partOfSpeech,
                EntryKind = kind, IdentityProfile = profile, VariantCode = variant }, Json);
        try
        {
            if (job.OperationId != root.Id || job.CandidateId.HasValue
                && (candidate is null || candidate.Id != job.CandidateId || candidate.OperationId != root.Id))
                throw new DictionaryAiProviderException("usage_mismatch");
            if (string.IsNullOrWhiteSpace(job.ContextJson))
            {
                if (chargeable) throw new DictionaryAiProviderException("usage_mismatch");
                if (candidate is null) return null;
                var identity = new DictionaryAiLexicalIdentity(candidate.IdentityProfile!, candidate.VariantCode!);
                identity.Validate();
                if (candidate.PartOfSpeechCode != "verb") throw new DictionaryAiProviderException("usage_mismatch");
                return Identity(candidate.Lemma, candidate.PartOfSpeechCode, candidate.EntryKind,
                    identity.ProfileVersion, identity.VariantCode);
            }
            using var document = JsonDocument.Parse(job.ContextJson);
            var context = document.RootElement;
            RejectAmbiguousMetadata(context, "usage_mismatch");
            var binding = context.GetProperty("binding");
            var request = context.GetProperty("request");
            var definitionWire=DictionaryLazyContract.IsReferenceDefinition(job.SchemaVersion);
            var expectedDefinitionProfile = DictionaryLazyContract.IsTranslationDefinition(job.SchemaVersion)
                ? DictionaryLazyContract.TranslationDefinitionProfile : DictionaryLazyContract.DefinitionProfile;
            if (context.GetProperty("schemaVersion").GetString() != (definitionWire?"lexiloop-query-job-context-v4":"lexiloop-query-job-context-v3")
                || definitionWire && (!context.TryGetProperty("definitionProfile",out var definitionProfile)
                    || definitionProfile.GetString()!=expectedDefinitionProfile)
                || binding.GetProperty("learningLanguageId").GetGuid() != root.LearningLanguageId
                || binding.GetProperty("referenceLanguageId").GetGuid() != root.ReferenceLanguageId
                || request.GetProperty("schemaVersion").GetString() != job.SchemaVersion
                || request.GetProperty("stage").GetString() != KindText(job.Stage)
                || request.GetProperty("learningLanguage").GetString() != "de"
                || request.GetProperty("referenceLanguage").GetString() != "en"
                || request.GetProperty("completenessProfileVersion").GetString() != root.ProfileVersion)
                throw new DictionaryAiProviderException("usage_mismatch");
            if (job.Purpose == DictionaryQueryJobPurpose.Discovery)
            {
                if (binding.GetProperty("expectedLexicalIdentity").ValueKind != JsonValueKind.Null
                    || binding.GetProperty("wordLexemeId").ValueKind != JsonValueKind.Null
                    || binding.GetProperty("candidateId").ValueKind != JsonValueKind.Null)
                    throw new DictionaryAiProviderException("usage_mismatch");
                return null;
            }
            if (DictionaryLazyContract.IsLazy(job.SchemaVersion)
                || root.LimitsVersion == DictionaryQueryCapacity.LimitsVersion && job.Stage == DictionaryAiStage.Pronunciation)
            {
                if (job.WordLexemeId is null || binding.GetProperty("wordLexemeId").GetGuid() != job.WordLexemeId)
                    throw new DictionaryAiProviderException("usage_mismatch");
                var lazyData = request.GetProperty("existingData");
                var lazyOwner = lazyData.TryGetProperty("lexeme", out var nestedOwner) ? nestedOwner : lazyData;
                if (lazyOwner.GetProperty("partOfSpeechCode").GetString() != "verb")
                    throw new DictionaryAiProviderException("usage_mismatch");
                var lazyLemma = Word.Normalize(lazyOwner.GetProperty("lemma").GetString()!);
                var lazyKind = Enum.Parse<LexicalEntryKind>(lazyOwner.GetProperty("entryKind").GetString()!, true);
                var identityElement = binding.GetProperty("expectedLexicalIdentity");
                var lazyIdentity = identityElement.ValueKind == JsonValueKind.Null ? null
                    : identityElement.Deserialize<DictionaryAiLexicalIdentity>(IdentityJson);
                if (lazyIdentity is null && candidate?.WordLexemeId == job.WordLexemeId
                    && candidate.IdentityProfile is not null)
                    lazyIdentity = new(candidate.IdentityProfile, candidate.VariantCode!);
                if (lazyIdentity is not null)
                {
                    lazyIdentity.Validate();
                    return Identity(lazyLemma, "verb", lazyKind, lazyIdentity.ProfileVersion, lazyIdentity.VariantCode);
                }
                return JsonSerializer.Serialize(new { Owner = job.WordLexemeId, root.LearningLanguageId, root.ReferenceLanguageId }, Json);
            }
            var expected = binding.GetProperty("expectedLexicalIdentity")
                .Deserialize<DictionaryAiLexicalIdentity>(IdentityJson)
                ?? throw new DictionaryAiProviderException("usage_mismatch");
            expected.Validate();
            var data = request.GetProperty("existingData");
            var owner = data.TryGetProperty("lexeme", out var lexeme) ? lexeme : data;
            var recorded = owner.GetProperty("lexicalIdentity").Deserialize<DictionaryAiLexicalIdentity>(IdentityJson);
            var lemma = Word.Normalize(owner.GetProperty("lemma").GetString()
                ?? throw new DictionaryAiProviderException("usage_mismatch"));
            var part = owner.GetProperty("partOfSpeechCode").GetString();
            var entryKind = owner.GetProperty("entryKind").GetString();
            if (recorded != expected || part != "verb" || !Enum.TryParse<LexicalEntryKind>(entryKind, true, out var kind)
                || !Enum.IsDefined(kind) || Kind(kind) != entryKind)
                throw new DictionaryAiProviderException("usage_mismatch");
            if (job.CandidateId.HasValue && (binding.GetProperty("candidateId").GetGuid() != candidate!.Id
                || candidate.Lemma != lemma || candidate.PartOfSpeechCode != part || candidate.EntryKind != kind
                || candidate.IdentityProfile != expected.ProfileVersion || candidate.VariantCode != expected.VariantCode))
                throw new DictionaryAiProviderException("usage_mismatch");
            var ownerId = binding.GetProperty("wordLexemeId");
            if (job.WordLexemeId.HasValue && ownerId.GetGuid() != job.WordLexemeId.Value)
                throw new DictionaryAiProviderException("usage_mismatch");
            if (ownerId.ValueKind != JsonValueKind.Null)
            {
                var ownerRef = owner.GetProperty("lexemeRef").GetString();
                if (binding.GetProperty("referenceMap").EnumerateArray().Count(item =>
                    item.GetProperty("entityId").GetGuid() == ownerId.GetGuid()
                    && item.GetProperty("entityKind").GetString() == "lexeme"
                    && item.GetProperty("reference").GetString() == ownerRef) != 1)
                    throw new DictionaryAiProviderException("usage_mismatch");
            }
            return Identity(lemma, part!, kind, expected.ProfileVersion, expected.VariantCode);
        }
        catch (Exception exception) when (exception is JsonException or DictionaryAiContractException
            or InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException)
        {
            throw new DictionaryAiProviderException("usage_mismatch");
        }
    }
}
