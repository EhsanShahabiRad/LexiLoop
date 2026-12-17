using System.Data;
using System.Data.Common;
using System.Text.Json;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore(
    DbContextOptions<LexiLoopDbContext> options,
    IDateTimeProvider clock,
    DictionaryCoreCoveragePolicy? coveragePolicy = null,
    DictionaryQueryRuntimePolicy? queryPolicy = null,
    IDictionaryQueryAllocation? queryAllocation = null,
    DictionaryQueryDispatchGate? queryGate = null,
    OpenAiDictionaryCallLimiter? queryLimiter = null,
    ICurrentUserService? queryUser = null,
    LexiLoop.Application.Dictionary.Review.IDictionaryCorrectionReviewer? correctionReviewer = null,
    OpenAiDictionaryModels? dictionaryModels = null) : IDictionaryAiRuntimeStore, IDictionaryAiWorkAttemptRecorder
{
    private readonly OpenAiDictionaryModels models = dictionaryModels ?? OpenAiDictionaryModels.Default;
    private readonly Dictionary<Guid, Binding> bindings = [];
    private readonly Dictionary<Guid, string> references = [];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const long CoordinationLock = 744991001;

    private LexiLoopDbContext Open() => new(options);

    private static DbException? FindDatabaseException(Exception exception)
    {
        while ((exception is DbUpdateException or InvalidOperationException) && exception.InnerException is not null)
        {
            exception = exception.InnerException;
        }

        return exception as DbException;
    }

    private async Task LockAsync(LexiLoopDbContext db, CancellationToken token)
    {
        if (!db.Database.IsNpgsql())
        {
            throw new DictionaryAiProviderException("postgresql_required");
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({CoordinationLock})", token);
    }

    public async Task<DictionaryAiStageWork?> AcquireAsync(DictionaryResolutionRequest request,
        DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadlineUtc, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await AcquireCoreAsync(request, candidate, stage, deadlineUtc, cancellationToken);
            }
            catch (Exception exception) when (attempt < 12 && clock.UtcNow < deadlineUtc
                && FindDatabaseException(exception) is Npgsql.PostgresException { SqlState: "40001" })
            {
                await Task.Delay(10, cancellationToken);
            }
            catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
            {
                throw new DictionaryAiProviderException("persistence_unavailable");
            }
        }
    }

    private async Task<DictionaryAiStageWork?> AcquireCoreAsync(DictionaryResolutionRequest request,
        DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadlineUtc, CancellationToken cancellationToken,
        DictionaryAiIdentityCandidate? identityCandidate = null, bool identityAware = false)
    {
        if (deadlineUtc.Kind != DateTimeKind.Utc || clock.UtcNow >= deadlineUtc
            || request.LearningLanguage != "de" || request.ReferenceLanguage != "en")
        {
            throw new DictionaryAiProviderException("unsupported_profile");
        }

        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAsync(db, cancellationToken);
        var (learning, reference) = await LanguagesAsync(db, cancellationToken);
        WordLexeme? lexeme = null;
        DictionaryComponentState[] states = [];
        object body;
        if (stage == "query_resolution")
        {
            var discovered = identityAware
                ? (await DiscoverIdentityCoreAsync(db, request, cancellationToken)).Count
                : (await DiscoverCoreAsync(db, request, cancellationToken)).Count;
            if (discovered > 0 && !identityAware)
            {
                return Satisfied(stage, request, null, deadlineUtc);
            }

            body = identityAware ? await IdentityQueryAsync(db, request, cancellationToken)
                : new DictionaryAiQueryResolutionRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", []);
        }
        else
        {
            lexeme = identityAware ? await FindIdentityOwnerAsync(db, identityCandidate!, learning, cancellationToken)
                : await FindLexemeAsync(db, candidate!, learning, cancellationToken)
                    ?? throw new DictionaryAiProviderException("canonical_identity_required");
            if (!identityAware && candidate!.PartOfSpeechCode != "verb")
            {
                throw new DictionaryAiProviderException("unsupported_profile");
            }

            if (stage == "sense_inventory" && lexeme.Senses.Count > 0
                || stage == "translation_completion" && lexeme.Senses.Count > 0
                    && lexeme.Senses.All(sense => sense.Translations.Any(item => item.TargetLanguageId == reference)))
            {
                return Satisfied(stage, request, lexeme.Id, deadlineUtc);
            }

            var nowForCoverage = clock.UtcNow;
            if (stage is "sense_inventory" or "translation_completion")
            {
                var ownerStates = db.DictionaryComponentStates.Where(state => state.WordLexemeId == lexeme.Id)
                    .Select(state => state.Id);
                var queuedCoverage = await db.DictionaryAiWorkItems.Where(item => CoverageSchemas.Contains(item.SchemaVersion)
                    && item.ComponentStateId.HasValue && ownerStates.Contains(item.ComponentStateId.Value)
                    && item.Status == DictionaryAiWorkStatus.Pending).Select(item => item.Id).ToArrayAsync(cancellationToken);
                await db.DictionaryAiWorkItems.Where(item => queuedCoverage.Contains(item.Id))
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Cancelled)
                        .SetProperty(item => item.LastFailureCode, "core_priority").SetProperty(item => item.CompletedAtUtc, nowForCoverage)
                        .SetProperty(item => item.RetentionExpiresAtUtc, nowForCoverage.AddDays(7))
                        .SetProperty(item => item.UpdatedAtUtc, nowForCoverage), cancellationToken);
            }

            if (await db.DictionaryAiWorkItems.AnyAsync(item => CoverageSchemas.Contains(item.SchemaVersion)
                && item.ComponentState != null && item.ComponentState.WordLexemeId == lexeme.Id
                && (item.Status == DictionaryAiWorkStatus.Pending
                    || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > nowForCoverage), cancellationToken))
            {
                return null;
            }

            if (await CoverageConflictAsync(db, lexeme.Id, null, nowForCoverage, cancellationToken))
                return null;

            var correctionAdmission = await CorrectionAdmissionAsync(db, lexeme.Id, reference, cancellationToken);
            if (correctionAdmission is not null) throw new DictionaryAiProviderException(correctionAdmission);
            states = await EnsureStatesAsync(db, lexeme, stage, reference, cancellationToken);
            if (states.Any(state => state.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview
                or DictionaryComponentReviewStatus.Rejected))
            {
                throw new DictionaryAiProviderException("component_blocked");
            }

            if (stage is not ("sense_inventory" or "translation_completion")
                && states.All(state => state.CoverageStatus == DictionaryComponentCoverageStatus.Complete
                    && state.CompletenessProfileVersion == "de-verb-v1"))
            {
                return Satisfied(stage, request, lexeme.Id, deadlineUtc);
            }

            body = identityAware ? BuildIdentityRequest(request, lexeme, stage, reference)
                : BuildRequest(request, lexeme, stage, reference);
        }

        var scope = new DictionaryAiWorkScope(stage, identityAware ? DictionaryAiIdentityContract.Schema(stage) : Schema(stage), "de-verb-v1",
            request.Text, request.QueryLanguage, "de", "en", lexeme is null ? null : Ref(lexeme.Id, "lexeme"));
        var key = stage == "query_resolution"
            ? $"ai:v1:{stage}:de:en:{request.QueryLanguage}:{scope.SchemaVersion}:de-verb-v1:{Word.Normalize(request.Text)}"
            : $"ai:v1:{stage}:de:en:{lexeme!.Id:N}:{scope.SchemaVersion}:de-verb-v1";
        var now = clock.UtcNow;
        if (identityAware) key = key.Replace("ai:v1:", "ai:v2:", StringComparison.Ordinal);
        var localClaims = bindings.Values.Where(value => !value.Finished).Select(value => value.Work.Permit.WorkItemId).ToArray();
        if (body is DictionaryAiIdentityQueryRequest identityQuery)
        {
            foreach (var owner in identityQuery.ExistingData)
            {
                var id = Id(owner.Reference);
                var marker = $":owner:{id:N}:";
                if (await CoverageConflictAsync(db, id, null, now, cancellationToken)
                    || await db.DictionaryAiWorkItems.AnyAsync(item => !localClaims.Contains(item.Id)
                        && item.OperationKey.Contains(marker) && (item.Status == DictionaryAiWorkStatus.Pending
                            || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), cancellationToken))
                    return null;
                key += marker;
            }
        }
        else if (lexeme is not null)
        {
            var marker = $":owner:{lexeme.Id:N}:";
            if (await db.DictionaryAiWorkItems.AnyAsync(item => !localClaims.Contains(item.Id)
                && item.Stage == DictionaryAiStage.QueryResolution && item.OperationKey.Contains(marker)
                && (item.Status == DictionaryAiWorkStatus.Pending
                    || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), cancellationToken))
                return null;
        }
        var queryLanguage = request.QueryLanguage == "de" ? learning : reference;
        var normalizedQuery = Word.Normalize(request.Text);
        if (stage == "query_resolution" && await db.DictionaryAiWorkItems.AnyAsync(item =>
            item.Stage == DictionaryAiStage.QueryResolution && item.LearningLanguageId == learning
            && item.ReferenceLanguageId == reference && item.QueryLanguageId == queryLanguage
            && item.NormalizedQueryText == normalizedQuery
            && (item.Status == DictionaryAiWorkStatus.Pending
                || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), cancellationToken))
            return null;

        await db.DictionaryAiWorkItems.Where(item => item.OperationKey == key
            && (item.Status == DictionaryAiWorkStatus.Pending || item.Status == DictionaryAiWorkStatus.InProgress)
            && (!item.LeaseExpiresAtUtc.HasValue || item.LeaseExpiresAtUtc <= now))
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Cancelled)
                .SetProperty(item => item.LastFailureCode, "lease_expired").SetProperty(item => item.CompletedAtUtc, now)
                .SetProperty(item => item.RetentionExpiresAtUtc, now.AddDays(7)).SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);
        if (await db.DictionaryAiWorkItems.AnyAsync(item => item.OperationKey == key
            && (item.Status == DictionaryAiWorkStatus.Pending || item.Status == DictionaryAiWorkStatus.InProgress), cancellationToken))
        {
            return null;
        }

        var item = stage == "query_resolution"
            ? DictionaryAiWorkItem.CreateQueryResolution(key, learning, reference,
                request.QueryLanguage == "de" ? learning : reference, request.Text, scope.SchemaVersion)
            : DictionaryAiWorkItem.CreateComponentWork(key, Stage(stage), states[0], learning, reference,
                states[0].ContentRevision, scope.SchemaVersion, "de-verb-v1");
        db.DictionaryAiWorkItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        var lease = Guid.NewGuid();
        await db.DictionaryAiWorkItems.Where(row => row.Id == item.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, DictionaryAiWorkStatus.InProgress)
                .SetProperty(row => row.LeaseToken, lease).SetProperty(row => row.LeaseExpiresAtUtc, now.AddSeconds(120))
                .SetProperty(row => row.StartedAtUtc, now).SetProperty(row => row.UpdatedAtUtc, now), cancellationToken);
        var work = new DictionaryAiStageWork(scope, new(item.Id, lease, now.AddSeconds(120), deadlineUtc), body, lexeme?.Id);
        var revisions = lexeme?.ComponentStates.ToDictionary(state => state.Id,
            state => (state.ContentRevision, state.ReviewStatus, state.CoverageStatus, state.CompletenessProfileVersion, state.ReviewedRevision)) ?? [];
        var binding = new Binding(work, lexeme is null ? string.Empty : Stamp(lexeme), revisions, states.Select(state => state.Id).ToArray())
        {
            IdentitySiblingStamp = identityAware && lexeme is not null
                ? await IdentitySiblingStampAsync(db, lexeme, cancellationToken) : null,
            IdentityQuerySnapshot = body is DictionaryAiIdentityQueryRequest queryBody
                ? JsonSerializer.Serialize(queryBody.ExistingData, Json) : null,
            CorrectionBaseSnapshot = lexeme is null ? null : await CorrectionBaseAsync(db, work, reference, cancellationToken)
        };
        await transaction.CommitAsync(cancellationToken);
        foreach (var previous in bindings.Values.Where(value => value.Work.Scope == scope))
        {
            previous.Finished = true;
        }

        bindings.Add(item.Id, binding);
        return work;
    }

    public async ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken cancellationToken = default)
    {
        try
        {
            if (OwnsQueryWork(scope)) return await QueryPermitAsync(scope, cancellationToken);
            return await GetPermitCoreAsync(scope, cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
        {
            return null;
        }
    }

    private async ValueTask<DictionaryAiWorkPermit?> GetPermitCoreAsync(DictionaryAiWorkScope scope, CancellationToken cancellationToken = default)
    {
        var binding = bindings.Values.SingleOrDefault(value => value.Work.Scope == scope && !value.Finished);
        if (binding is null || clock.UtcNow >= binding.Work.Permit.DeadlineUtc)
        {
            return null;
        }

        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAsync(db, cancellationToken);
        if (!await OwnedAsync(db, binding.Work, cancellationToken) || !await UnchangedAsync(db, binding, cancellationToken))
        {
            return null;
        }

        if (binding.Work.LexemeId.HasValue)
        {
            var (_, reference) = await LanguagesAsync(db, cancellationToken);
            if (await CorrectionAdmissionAsync(db, binding.Work.LexemeId.Value, reference, cancellationToken) is not null)
                return null;
        }
        var now = clock.UtcNow;
        var expiry = now.AddSeconds(120);
        await db.DictionaryAiWorkItems.Where(item => item.Id == binding.Work.Permit.WorkItemId)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.LeaseExpiresAtUtc, expiry)
                .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return binding.Work.Permit with { LeaseExpiresAtUtc = expiry };
    }

    public async Task RecordAttemptAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken cancellationToken)
    {
        var binding = bindings.GetValueOrDefault(permit.WorkItemId);
        if (binding is null || binding.Work.Scope != scope || binding.Work.Permit.LeaseToken != permit.LeaseToken
            || await GetPermitAsync(scope, cancellationToken) is null)
        {
            throw new DictionaryAiProviderException("work_not_owned");
        }

        await using var db = Open();
        var now = clock.UtcNow;
        var changed = await db.DictionaryAiWorkItems.Where(item => item.Id == permit.WorkItemId
            && item.LeaseToken == permit.LeaseToken && item.Status == DictionaryAiWorkStatus.InProgress
            && item.LeaseExpiresAtUtc > now
            && (!CoverageSchemas.Contains(scope.SchemaVersion) || item.AttemptCount < 2))
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.AttemptCount, item => item.AttemptCount + 1)
                .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);
        if (changed != 1)
        {
            throw new DictionaryAiProviderException("work_not_owned");
        }
    }

    public async Task FinishAsync(DictionaryAiStageWork work, string? failureCode, CancellationToken cancellationToken)
    {
        if (!bindings.TryGetValue(work.Permit.WorkItemId, out var binding) || !ReferenceEquals(binding.Work, work) || binding.Finished)
        {
            return;
        }

        if (failureCode is not null)
        {
            _ = new DictionaryAiProviderException(failureCode);
        }

        await using var db = Open();
        var now = clock.UtcNow;
        await db.DictionaryAiWorkItems.Where(item => item.Id == work.Permit.WorkItemId
            && item.LeaseToken == work.Permit.LeaseToken && item.Status == DictionaryAiWorkStatus.InProgress
            && item.LeaseExpiresAtUtc > now)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status,
                    failureCode == "cancelled" ? DictionaryAiWorkStatus.Cancelled
                        : failureCode == null && binding.Committed ? DictionaryAiWorkStatus.Succeeded : DictionaryAiWorkStatus.Failed)
                .SetProperty(item => item.LastFailureCode, failureCode)
                .SetProperty(item => item.CompletedAtUtc, now).SetProperty(item => item.RetentionExpiresAtUtc, now.AddDays(7))
                .SetProperty(item => item.UpdatedAtUtc, now).SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null)
                .SetProperty(item => item.LeaseToken, (Guid?)null), cancellationToken);
        binding.Finished = true;
    }

    private async Task<bool> OwnedAsync(LexiLoopDbContext db, DictionaryAiStageWork work, CancellationToken token)
    {
        var now = clock.UtcNow;
        if (now >= work.Permit.DeadlineUtc)
        {
            return false;
        }

        return await db.DictionaryAiWorkItems.AnyAsync(item => item.Id == work.Permit.WorkItemId
            && item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseToken == work.Permit.LeaseToken
            && item.LeaseExpiresAtUtc > now, token);
    }

    private async Task<bool> UnchangedAsync(LexiLoopDbContext db, Binding binding, CancellationToken token)
    {
        if (binding.Work.LexemeId is null)
        {
            if (binding.IdentityQuerySnapshot is null) return true;
            var query = new DictionaryResolutionRequest(binding.Work.Scope.QueryText, binding.Work.Scope.QueryLanguage, "de", "en");
            return binding.IdentityQuerySnapshot == JsonSerializer.Serialize((await IdentityQueryAsync(db, query, token)).ExistingData, Json);
        }
        if (binding.IdentitySiblingStamp is not null)
        {
            var owner = await GraphAsync(db, binding.Work.LexemeId.Value, token);
            if (owner is null || binding.IdentitySiblingStamp != await IdentitySiblingStampAsync(db, owner, token)) return false;
        }

        var lexeme = binding.CoreReferenceLanguageId.HasValue
            ? await CoverageGraphAsync(db, binding.Work.LexemeId.Value, binding.CoreReferenceLanguageId.Value, token)
            : await GraphAsync(db, binding.Work.LexemeId.Value, token);
        if (binding.CoreReferenceLanguageId.HasValue)
        {
            return lexeme is not null && CoreStamp(lexeme, binding.CoreReferenceLanguageId.Value) == binding.Stamp;
        }

        return lexeme is not null && Stamp(lexeme) == binding.Stamp
            && lexeme.ComponentStates.Count == binding.Revisions.Count
            && lexeme.ComponentStates.All(state => binding.Revisions.TryGetValue(state.Id, out var revision)
                && revision == (state.ContentRevision, state.ReviewStatus, state.CoverageStatus, state.CompletenessProfileVersion, state.ReviewedRevision));
    }

    private static DictionaryAiStageWork Satisfied(string stage, DictionaryResolutionRequest request, Guid? lexemeId, DateTime deadline) =>
        new(new(stage, Schema(stage), "de-verb-v1", request.Text, request.QueryLanguage, "de", "en", null),
            new(Guid.Empty, Guid.Empty, deadline, deadline), new DictionaryAiStageSatisfied(), lexemeId);

    private static string Schema(string stage) => stage switch
    {
        "query_resolution" => DictionaryAiQueryResolutionContract.SchemaVersion,
        "sense_inventory" => DictionaryAiEnrichmentContract.SenseInventorySchemaVersion,
        "translation_completion" => DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion,
        "grammar_morphology" => DictionaryAiGrammarContract.SchemaVersion,
        "lexical_relations" => DictionaryAiLexicalRelationsContract.SchemaVersion,
        "pronunciation" => DictionaryAiPronunciationContract.SchemaVersion,
        _ => throw new DictionaryAiProviderException("unsupported_stage")
    };

    private static DictionaryAiStage Stage(string stage) => stage switch
    {
        "sense_inventory" => DictionaryAiStage.SenseInventory,
        "translation_completion" => DictionaryAiStage.TranslationCompletion,
        "grammar_morphology" => DictionaryAiStage.GrammarMorphology,
        "lexical_relations" => DictionaryAiStage.LexicalRelations,
        "pronunciation" => DictionaryAiStage.Pronunciation,
        _ => DictionaryAiStage.QueryResolution
    };

    private sealed class Binding(DictionaryAiStageWork work,
        string stamp, Dictionary<Guid, (int Revision, DictionaryComponentReviewStatus Review, DictionaryComponentCoverageStatus Coverage, string Profile, int? Reviewed)> revisions, Guid[] ownedStates)
    {
        internal DictionaryAiStageWork Work { get; } = work;
        internal string Stamp { get; set; } = stamp;
        internal string? IdentitySiblingStamp { get; init; }
        internal string? CorrectionBaseSnapshot { get; init; }
        internal string? IdentityQuerySnapshot { get; init; }
        internal Guid? CoreReferenceLanguageId { get; init; }
        internal Dictionary<Guid, (int Revision, DictionaryComponentReviewStatus Review, DictionaryComponentCoverageStatus Coverage, string Profile, int? Reviewed)> Revisions { get; } = revisions;
        internal Guid[] OwnedStates { get; } = ownedStates;
        internal bool Committed { get; set; }
        internal bool Finished { get; set; }
    }
}
