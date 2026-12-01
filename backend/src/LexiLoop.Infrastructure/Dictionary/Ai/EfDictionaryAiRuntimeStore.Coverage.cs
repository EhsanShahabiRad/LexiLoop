using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryCoreCoverageStore
{
    private readonly DictionaryCoreCoverageContract coverageContract = new();
    private bool IdentityCoverage => coveragePolicy?.ProtocolVersion switch
    {
        null or "v1" => false, "v2" => true,
        _ => throw new DictionaryAiProviderException("unsupported_schema")
    };
    private string CoverageSchema => IdentityCoverage ? DictionaryAiIdentityContract.CoverageSchema
        : DictionaryCoreCoverageContract.SchemaVersion;

    public Task EnqueueAsync(IReadOnlyList<Guid> lexemeIds, CancellationToken cancellationToken) =>
        RetryCoverageAsync(async () =>
        {
            await using var db = Open();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            var (learning, reference) = await LanguagesAsync(db, cancellationToken);
            var verb = await db.PartsOfSpeech.Where(part => part.Code == "verb").Select(part => part.Id).SingleAsync(cancellationToken);
            var now = clock.UtcNow;
            if (await db.DictionaryAiWorkItems.CountAsync(item => CoverageSchemas.Contains(item.SchemaVersion)
                && item.Status == DictionaryAiWorkStatus.Pending, cancellationToken) >= 100)
            {
                return false;
            }

            foreach (var id in lexemeIds.Where(id => id != Guid.Empty).Distinct().Take(16))
            {
                var lexeme = await CoverageGraphAsync(db, id, reference, cancellationToken);
                if (lexeme is null || lexeme.Word.LanguageId != learning || lexeme.PartOfSpeechId != verb
                    || !UsableCore(lexeme, reference) || BlockedCore(lexeme, reference)
                    || FreshCore(lexeme, reference, now) || IdentityCoverage && ReadIdentity(lexeme) is null)
                {
                    continue;
                }

                if (await CorrectionAdmissionAsync(db, lexeme.Id, reference, cancellationToken) is not null)
                    continue;
                var key = CoverageKey(id);
                if (await db.DictionaryAiWorkItems.AnyAsync(item => item.OperationKey == key
                    && (item.Status == DictionaryAiWorkStatus.Pending || item.Status == DictionaryAiWorkStatus.InProgress), cancellationToken)
                    || await CoverageConflictAsync(db, id, null, now, cancellationToken)
                    || await IdentityQueryConflictAsync(db, id, now, cancellationToken)
                    || await db.DictionaryAiWorkItems.AnyAsync(item => item.OperationKey == key
                        && (item.Status == DictionaryAiWorkStatus.Failed || item.Status == DictionaryAiWorkStatus.Cancelled)
                        && item.CompletedAtUtc > now.AddMinutes(-15), cancellationToken))
                {
                    continue;
                }

                var states = await EnsureCoverageStatesAsync(db, lexeme, reference, cancellationToken);
                var anchor = states.Single(state => state.ComponentType == DictionaryComponentType.SenseInventory);
                db.DictionaryAiWorkItems.Add(DictionaryAiWorkItem.CreateComponentWork(key,
                    DictionaryAiStage.SenseInventory, anchor, learning, reference, anchor.ContentRevision,
                    CoverageSchema, "de-verb-v1"));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            }

            return false;
        }, cancellationToken);

    public Task<DictionaryAiStageWork?> AcquireNextAsync(DateTime deadlineUtc, CancellationToken cancellationToken) =>
        RetryCoverageAsync(async () =>
        {
            if (deadlineUtc.Kind != DateTimeKind.Utc || clock.UtcNow >= deadlineUtc)
            {
                throw new DictionaryAiProviderException("deadline_exceeded");
            }

            await using var db = Open();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            var (learning, reference) = await LanguagesAsync(db, cancellationToken);
            var verb = await db.PartsOfSpeech.Where(part => part.Code == "verb").Select(part => part.Id).SingleAsync(cancellationToken);
            var now = clock.UtcNow;
            var pending = await db.DictionaryAiWorkItems.AsNoTracking().Where(item =>
                item.SchemaVersion == CoverageSchema
                && (item.Status == DictionaryAiWorkStatus.Pending
                    || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc <= now))
                .OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).Take(100).ToArrayAsync(cancellationToken);
            foreach (var item in pending)
            {
                var id = await db.DictionaryComponentStates.Where(state => state.Id == item.ComponentStateId)
                    .Select(state => (Guid?)state.WordLexemeId).SingleOrDefaultAsync(cancellationToken);
                var lexeme = id.HasValue ? await CoverageGraphAsync(db, id.Value, reference, cancellationToken) : null;
                if (lexeme is null || item.LearningLanguageId != learning || item.ReferenceLanguageId != reference
                    || item.Stage != DictionaryAiStage.SenseInventory || item.CompletenessProfileVersion != "de-verb-v1"
                    || lexeme.Word.LanguageId != learning || lexeme.PartOfSpeechId != verb
                    || !UsableCore(lexeme, reference) || BlockedCore(lexeme, reference) || FreshCore(lexeme, reference, now)
                    || item.AttemptCount >= 2 || IdentityCoverage && ReadIdentity(lexeme) is null)
                {
                    await CloseQueuedCoverageAsync(db, item.Id, now, item.AttemptCount >= 2
                        ? "assessment_attempt_limit" : "assessment_not_eligible", cancellationToken);
                    continue;
                }

                var correctionAdmission = await CorrectionAdmissionAsync(db, lexeme.Id, reference, cancellationToken);
                if (correctionAdmission is not null)
                {
                    await CloseQueuedCoverageAsync(db, item.Id, now, correctionAdmission, cancellationToken);
                    continue;
                }
                if (await CoverageConflictAsync(db, lexeme.Id, item.Id, now, cancellationToken)
                    || await IdentityQueryConflictAsync(db, lexeme.Id, now, cancellationToken))
                {
                    continue;
                }

                var states = await EnsureCoverageStatesAsync(db, lexeme, reference, cancellationToken);
                DictionaryCoreCoverageRequest request;
                try
                {
                    request = BuildCoverageRequest(lexeme, reference);
                    coverageContract.ValidateRequest(request);
                }
                catch (Exception exception) when (exception is DictionaryAiContractException or DictionaryAiProviderException)
                {
                    await CloseQueuedCoverageAsync(db, item.Id, now, "assessment_context_invalid", cancellationToken);
                    continue;
                }

                var lease = Guid.NewGuid();
                var anchor = states.Single(state => state.ComponentType == DictionaryComponentType.SenseInventory);
                await db.DictionaryAiWorkItems.Where(row => row.Id == item.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, DictionaryAiWorkStatus.InProgress)
                        .SetProperty(row => row.LeaseToken, lease).SetProperty(row => row.LeaseExpiresAtUtc, now.AddSeconds(120))
                        .SetProperty(row => row.StartedAtUtc, now).SetProperty(row => row.CompletedAtUtc, (DateTime?)null)
                        .SetProperty(row => row.LastFailureCode, (string?)null)
                        .SetProperty(row => row.RequestedContentRevision, anchor.ContentRevision)
                        .SetProperty(row => row.UpdatedAtUtc, now), cancellationToken);
                object body = IdentityCoverage
                    ? DictionaryAiIdentityStageRequest.Create(request, ReadIdentity(lexeme)
                        ?? throw new DictionaryAiProviderException("unsupported_identity")) : request;
                var scope = new DictionaryAiWorkScope(request.Stage, CoverageSchema, "de-verb-v1",
                    request.QueryText, "de", "de", "en", request.ExistingData.LexemeRef);
                var work = new DictionaryAiStageWork(scope, new(item.Id, lease, now.AddSeconds(120), deadlineUtc), body, lexeme.Id);
                var binding = new Binding(work, CoreStamp(lexeme, reference), [], states.Select(state => state.Id).ToArray())
                {
                    CoreReferenceLanguageId = reference,
                    IdentitySiblingStamp = IdentityCoverage ? await IdentitySiblingStampAsync(db, lexeme, cancellationToken) : null,
                    CorrectionBaseSnapshot = await CorrectionBaseAsync(db, work, reference, cancellationToken)
                };
                await transaction.CommitAsync(cancellationToken);
                if (bindings.TryGetValue(item.Id, out var prior))
                {
                    prior.Finished = true;
                    bindings.Remove(item.Id);
                }

                bindings.Add(item.Id, binding);
                return work;
            }

            await transaction.CommitAsync(cancellationToken);
            return (DictionaryAiStageWork?)null;
        }, cancellationToken);

    public async Task CommitCoverageAsync(DictionaryAiStageWork work, DictionaryCoreCoverageResult result,
        int reviewIntervalMonths, CancellationToken cancellationToken)
    {
        var identityRequest = work.Request as DictionaryAiIdentityStageRequest;
        var request = (identityRequest?.LegacyRequest ?? work.Request) as DictionaryCoreCoverageRequest;
        if (reviewIntervalMonths is < 1 or > 12 || work.Scope.SchemaVersion != CoverageSchema
            || request is null
            || !bindings.TryGetValue(work.Permit.WorkItemId, out var binding)
            || !ReferenceEquals(binding.Work, work) || binding.Finished || binding.Committed)
        {
            throw new DictionaryAiProviderException("work_not_owned");
        }

        result = (DictionaryCoreCoverageResult)DictionaryAiCoreQualityContract.FreezeForPersistence(work, result);
        var semantic = result;
        if (identityRequest is not null)
        {
            identityContract.ValidateResult(identityRequest, result);
            semantic = (DictionaryCoreCoverageResult)DictionaryAiIdentityContract.SemanticResult(result);
        }
        coverageContract.ValidateResult(request, semantic);
        DictionaryAiCoreQualityContract.RequireApproval(work, result);
        if (result.Status != "completed")
        {
            throw new DictionaryAiProviderException("assessment_incomplete");
        }

        try
        {
            await using var db = Open();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await LockAsync(db, cancellationToken);
            if (!await OwnedAsync(db, work, cancellationToken) || !await UnchangedAsync(db, binding, cancellationToken))
            {
                throw new DictionaryAiProviderException("revision_conflict");
            }

            var (learning, reference) = await LanguagesAsync(db, cancellationToken);
            var lexeme = (await CoverageGraphAsync(db, work.LexemeId!.Value, reference, cancellationToken))!;
            if (identityRequest is not null)
                identityContract.ValidateResult(DictionaryAiIdentityStageRequest.Create(BuildCoverageRequest(lexeme, reference),
                    ReadIdentity(lexeme) ?? throw new DictionaryAiProviderException("unsupported_identity")), result);
            coverageContract.ValidateResult(BuildCoverageRequest(lexeme, reference), semantic);
            DictionaryAiCoreQualityContract.RequireApproval(work, result);
            var source = await SourceAsync(db, work, cancellationToken);
            var data = result.Data!;
            var newReferences = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in data.NewSenses)
            {
                var sense = item.Sense;
                var entity = lexeme.AddSense(learning, sense.DefinitionText, sense.UsageNote, sense.RegisterLabel,
                    sense.DomainLabel, displayOrder: lexeme.Senses.Select(value => value.DisplayOrder).DefaultIfEmpty(-1).Max() + 1,
                    sourceId: source.Id);
                db.WordSenses.Add(entity);
                newReferences.Add(item.Reference, Ref(entity.Id, "sense"));
            }

            var translations = data.NewTranslations.Select(item => newReferences.TryGetValue(item.SenseRef, out var mapped)
                ? item with { SenseRef = mapped } : item).ToArray();
            await AddTranslationsAsync(db, lexeme, new(
                DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion, "translation_completion",
                "completed", new(data.AcceptedTranslationRefs, translations), [], null), reference, source.Id, cancellationToken, identityRequest is not null);
            await db.SaveChangesAsync(cancellationToken);
            var states = await EnsureCoverageStatesAsync(db, lexeme, reference, cancellationToken);
            var changedSenses = translations.Select(item => Id(item.SenseRef)).ToHashSet();
            var now = clock.UtcNow;
            foreach (var state in states)
            {
                var contentChanged = state.ComponentType == DictionaryComponentType.SenseInventory
                    ? data.NewSenses.Count > 0 : state.WordSenseId.HasValue && changedSenses.Contains(state.WordSenseId.Value);
                var increment = binding.OwnedStates.Contains(state.Id)
                    && (contentChanged || state.CompletenessProfileVersion != "de-verb-v1") ? 1 : 0;
                await db.DictionaryComponentStates.Where(row => row.Id == state.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.ContentRevision, row => row.ContentRevision + increment)
                        .SetProperty(row => row.ReviewedRevision, row => row.ContentRevision + increment)
                        .SetProperty(row => row.CoverageStatus, DictionaryComponentCoverageStatus.Complete)
                        .SetProperty(row => row.ReviewStatus, DictionaryComponentReviewStatus.AiReviewed)
                        .SetProperty(row => row.CompletenessProfileVersion, "de-verb-v1")
                        .SetProperty(row => row.LastReviewSourceId, source.Id)
                        .SetProperty(row => row.LastReviewedAtUtc, now)
                        .SetProperty(row => row.NextReviewAtUtc, now.AddMonths(reviewIntervalMonths))
                        .SetProperty(row => row.UpdatedAtUtc, now), cancellationToken);
            }

            if (data.NewSenses.Count > 0)
            {
                await db.DictionaryComponentStates.Where(state => state.WordLexemeId == lexeme.Id
                    && (state.ComponentType == DictionaryComponentType.GrammarMorphology
                        || state.ComponentType == DictionaryComponentType.LexicalRelations))
                    .ExecuteUpdateAsync(set => set.SetProperty(state => state.ContentRevision, state => state.ContentRevision + 1)
                        .SetProperty(state => state.CoverageStatus, DictionaryComponentCoverageStatus.Partial)
                        .SetProperty(state => state.UpdatedAtUtc, now), cancellationToken);
            }

            var updated = await db.DictionaryAiWorkItems.Where(item => item.Id == work.Permit.WorkItemId
                && item.LeaseToken == work.Permit.LeaseToken && item.Status == DictionaryAiWorkStatus.InProgress
                && item.LeaseExpiresAtUtc > now)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Succeeded)
                    .SetProperty(item => item.ProviderSourceId, source.Id).SetProperty(item => item.LastFailureCode, (string?)null)
                    .SetProperty(item => item.CompletedAtUtc, now).SetProperty(item => item.RetentionExpiresAtUtc, now.AddDays(7))
                    .SetProperty(item => item.LeaseToken, (Guid?)null).SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);
            if (updated != 1 || clock.UtcNow >= work.Permit.DeadlineUtc)
            {
                throw new DictionaryAiProviderException("work_not_owned");
            }

            await transaction.CommitAsync(cancellationToken);
            binding.Committed = true;
            binding.Finished = true;
        }
        catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
        {
            throw new DictionaryAiProviderException("persistence_unavailable");
        }
    }

    private static Task<WordLexeme?> CoverageGraphAsync(LexiLoopDbContext db, Guid id, Guid reference, CancellationToken token) =>
        db.WordLexemes.Include(item => item.Word).Include(item => item.GrammarProfiles).Include(item => item.Senses)
            .ThenInclude(sense => sense.Translations.Where(item => item.TargetLanguageId == reference))
            .Include(item => item.ComponentStates.Where(state => state.ComponentType == DictionaryComponentType.SenseInventory
                || state.ComponentType == DictionaryComponentType.Translations && state.ReferenceLanguageId == reference))
            .AsSplitQuery().SingleOrDefaultAsync(item => item.Id == id, token);

    private DictionaryCoreCoverageRequest BuildCoverageRequest(WordLexeme lexeme, Guid reference)
    {
        var canonical = new DictionaryResolutionRequest(lexeme.Word.Text, "de", "de", "en");
        var source = (DictionaryAiSenseInventoryRequest)BuildRequest(canonical, lexeme, "sense_inventory", reference);
        return new(source.QueryText, "de", "de", "en", "de-verb-v1", source.ExistingData);
    }

    private DictionaryAiIdentityStageRequest BuildQueryCoverageRequest(WordLexeme lexeme, Guid reference,
        DictionaryAiLexicalIdentity identity, string schema)
    {
        var core = BuildCoverageRequest(lexeme, reference);
        return schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
            ? DictionaryCoreCoverageDiagnosticsContract.Create(core, identity,
                lexeme.Senses.OrderBy(item => item.Id).Select(item => new DictionaryCoverageSenseEvidence(
                    Ref(item.Id, "sense"), DictionarySenseMetadata.Qualifiers(item))).ToArray())
            : DictionaryAiIdentityStageRequest.Create(core, identity);
    }

    private static async Task<bool> CoverageConflictAsync(LexiLoopDbContext db, Guid lexeme, Guid? excluded,
        DateTime now, CancellationToken token) =>
        await db.DictionaryAiWorkItems.AnyAsync(item => item.Id != excluded && item.ComponentState != null
            && item.ComponentState.WordLexemeId == lexeme
            && (item.Status == DictionaryAiWorkStatus.Pending
                || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), token);

    private static Task<bool> IdentityQueryConflictAsync(
        LexiLoopDbContext db, Guid lexeme, DateTime now, CancellationToken token)
    {
        var marker = $":owner:{lexeme:N}:";
        return db.DictionaryAiWorkItems.AnyAsync(item => item.Stage == DictionaryAiStage.QueryResolution
            && item.OperationKey.Contains(marker) && (item.Status == DictionaryAiWorkStatus.Pending
                || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), token);
    }

    private static bool UsableCore(WordLexeme lexeme, Guid reference) =>
        lexeme.Senses.Any(sense => sense.Translations.Any(item => item.TargetLanguageId == reference
            && !string.IsNullOrWhiteSpace(item.TranslationText)));

    private static IEnumerable<DictionaryComponentState> CoreStates(WordLexeme lexeme, Guid reference) =>
        lexeme.ComponentStates.Where(state => state.ComponentType == DictionaryComponentType.SenseInventory
            || state.ComponentType == DictionaryComponentType.Translations && state.ReferenceLanguageId == reference);

    private static bool BlockedCore(WordLexeme lexeme, Guid reference) =>
        CoreStates(lexeme, reference).Any(state => state.ReviewStatus
            is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected);

    private static bool FreshCore(WordLexeme lexeme, Guid reference, DateTime now)
    {
        var states = CoreStates(lexeme, reference).ToArray();
        return states.Length == lexeme.Senses.Count + 1 && states.All(state =>
            state.CoverageStatus == DictionaryComponentCoverageStatus.Complete
            && state.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
            && state.ReviewedRevision == state.ContentRevision && state.CompletenessProfileVersion == "de-verb-v1"
            && state.LastReviewSourceId.HasValue && state.LastReviewedAtUtc.HasValue
            && state.LastReviewedAtUtc <= now && state.NextReviewAtUtc > now);
    }

    private static async Task<DictionaryComponentState[]> EnsureCoverageStatesAsync(
        LexiLoopDbContext db, WordLexeme lexeme, Guid reference, CancellationToken token)
    {
        await EnsureStatesAsync(db, lexeme, "sense_inventory", reference, token);
        await EnsureStatesAsync(db, lexeme, "translation_completion", reference, token);
        return CoreStates(lexeme, reference).ToArray();
    }

    private static string CoreStamp(WordLexeme lexeme, Guid reference) => JsonSerializer.Serialize(new
    {
        lexeme.WordId, lexeme.Word.Text, lexeme.Word.NormalizedText, lexeme.Word.LanguageId,
        lexeme.PartOfSpeechId, lexeme.EntryKind, lexeme.LexemeKey, lexeme.FeaturesJson,
        Senses = lexeme.Senses.OrderBy(sense => sense.Id).Select(sense => new
        {
            sense.Id, sense.DefinitionLanguageId, sense.DefinitionText, sense.UsageNote, sense.RegisterLabel, sense.DomainLabel,
            SemanticLabels = DictionarySenseMetadata.Read(sense),
            SemanticQualifiers = DictionarySenseMetadata.Qualifiers(sense),
            Translations = sense.Translations.Where(item => item.TargetLanguageId == reference).OrderBy(item => item.Id).Select(item => new
            {
                item.Id, item.TranslationText, item.TargetLanguageId, item.TargetWordId, item.TargetWordLexemeId,
                item.UsageNote, item.RegisterLabel
            })
        }),
        States = CoreStates(lexeme, reference).OrderBy(state => state.Id).Select(state => new
        {
            state.Id, state.WordSenseId, state.ReferenceLanguageId, state.CoverageStatus, state.ReviewStatus,
            state.ContentRevision, state.ReviewedRevision, state.CompletenessProfileVersion,
            state.LastReviewSourceId, state.LastReviewedAtUtc, state.NextReviewAtUtc
        })
    }, Json);

    private string CoverageKey(Guid id) => $"ai:coverage:{(IdentityCoverage ? "v2" : "v1")}:de:en:{id:N}:de-verb-v1";

    private static Task CloseQueuedCoverageAsync(LexiLoopDbContext db, Guid id, DateTime now,
        string failure, CancellationToken token) =>
        db.DictionaryAiWorkItems.Where(item => item.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Failed)
                .SetProperty(item => item.LastFailureCode, failure).SetProperty(item => item.CompletedAtUtc, now)
                .SetProperty(item => item.RetentionExpiresAtUtc, now.AddDays(7)).SetProperty(item => item.UpdatedAtUtc, now)
                .SetProperty(item => item.LeaseToken, (Guid?)null).SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null), token);

    private static async Task<TResult> RetryCoverageAsync<TResult>(Func<Task<TResult>> action, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (Exception exception) when (attempt < 12 && FindDatabaseException(exception) is Npgsql.PostgresException { SqlState: "40001" })
            {
                await Task.Delay(10, token);
            }
            catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
            {
                throw new DictionaryAiProviderException("persistence_unavailable");
            }
        }
    }
}
