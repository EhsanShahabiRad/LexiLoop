using System.Data.Common;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static LexiLoop.Infrastructure.Tests.DictionaryRuntimeTestDatabase;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCorrectionPersistenceTests
{
    [DictionaryPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureIsPrivateAtomicAndBlocksTheWholeStageWithoutChangingCanonicalData(bool identity)
    {
        var (database, store, work) = await SetupAsync(identity);
        var before = await StatesAsync(database);
        var review = Review(work);
        var result = await store.CaptureAsync(work, review, default);
        Assert.Equal("stored", result.Status);
        await store.FinishAsync(work, "assessment_failed", default);
        Assert.Equal(before, await StatesAsync(database));
        await using var db = database.Open();
        var parent = Assert.Single(await db.DictionaryCorrectionProposals.Include(item => item.Revisions).ToArrayAsync());
        Assert.Equal(DictionaryCorrectionStatus.Pending, parent.Status);
        var revision = Assert.Single(parent.Revisions);
        Assert.Equal(work.Permit.WorkItemId, revision.OriginWorkItemId);
        Assert.Equal(review.CaptureId, revision.CaptureId);
        Assert.Equal(1, revision.RevisionNumber);
        Assert.Equal(DictionaryCorrectionContract.CaptureVersion, parent.CaptureContractVersion);
        Assert.Equal(work.Scope.SchemaVersion, revision.ProviderSchemaVersion);
        Assert.Equal("fixture-model", revision.ConfiguredModel);
        Assert.Null(revision.ReturnedModel);
        using var snapshot = JsonDocument.Parse(parent.BaseSnapshot);
        Assert.Equal(DictionaryCorrectionContract.BaseVersion, snapshot.RootElement.GetProperty("schemaVersion").GetString());
        Assert.False(snapshot.RootElement.TryGetProperty("queryText", out _));
        Assert.Contains(snapshot.RootElement.GetProperty("targetBindings").EnumerateArray(),
            item => item.GetProperty("targetKind").GetString() == "word_sense");
        using var payload = JsonDocument.Parse(revision.ProposalPayload);
        Assert.Single(payload.RootElement.GetProperty("suggestions").EnumerateArray());
        Assert.Empty(payload.RootElement.GetProperty("evidence").EnumerateArray());
        Assert.False(payload.RootElement.TryGetProperty("data", out _));
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal("sich bewegen", (await db.WordSenses.SingleAsync()).DefinitionText);
        Assert.Equal("go", (await db.SenseTranslations.SingleAsync()).TranslationText);
        Assert.Empty(await db.DictionarySources.ToArrayAsync());
        Assert.Empty(await db.Users.ToArrayAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
        Assert.Empty(await db.Collections.ToArrayAsync());
        Assert.Empty(await db.ExampleSentences.ToArrayAsync());
        var completed = await db.DictionaryAiWorkItems.SingleAsync();
        Assert.Equal(DictionaryAiWorkStatus.Failed, completed.Status);
        Assert.Equal("correction_required", completed.LastFailureCode);
        Assert.Null(completed.LeaseToken);
        Assert.Null(completed.LeaseExpiresAtUtc);
        Assert.Null(completed.ProviderSourceId);
    }

    [DictionaryPostgresFact]
    public async Task CaptureReplayIsIdempotentAndConflictingIdentityCannotAppendARevision()
    {
        var (database, store, work) = await SetupAsync();
        var capture = Guid.NewGuid();
        var review = Review(work, capture);
        var first = await store.CaptureAsync(work, review, default);
        var second = await store.CaptureAsync(work, review, default);
        Assert.Equal(first, second);
        var changed = Review(work, capture, "anders gehen");
        Assert.Equal("unavailable", (await store.CaptureAsync(work, changed, default)).Status);
        await using var db = database.Open();
        Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Single(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
        await db.DictionaryAiWorkItems.ExecuteDeleteAsync();
        var retained = await db.DictionaryCorrectionProposalRevisions.AsNoTracking().SingleAsync();
        Assert.Null(retained.OriginWorkItemId);
        Assert.Equal(capture, retained.CaptureId);
    }

    [DictionaryPostgresFact]
    public async Task PendingSuppressionSurvivesScopesAliasesProtocolAndCooldown()
    {
        var (database, store, work) = await SetupAsync(true);
        Assert.Equal("stored", (await store.CaptureAsync(work, Review(work), default)).Status);
        database.Clock.UtcNow = database.Clock.UtcNow.AddDays(200);
        foreach (var protocol in new[] { "v1", "v2" })
        {
            var resumed = new EfDictionaryAiRuntimeStore(database.Options, database.Clock, new(true, 6, protocol));
            await resumed.EnqueueAsync([work.LexemeId!.Value], default);
            Assert.Null(await resumed.AcquireNextAsync(database.Clock.UtcNow.AddMinutes(3), default));
            var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => resumed.AcquireAsync(
                new("geht", "de", "de", "en"), Candidate, "grammar_morphology",
                database.Clock.UtcNow.AddMinutes(3), default));
            Assert.Equal("correction_required", failure.ReasonCode);
        }
        await using var db = database.Open();
        Assert.Single(await db.DictionaryAiWorkItems.ToArrayAsync());
        Assert.Equal(DictionaryCorrectionStatus.Pending, (await db.DictionaryCorrectionProposals.SingleAsync()).Status);
    }

    [DictionaryPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CanonicalOrRevisionChangesMakeOldProposalStaleBeforeAnotherAssessment(bool revision)
    {
        var (database, store, work) = await SetupAsync();
        await store.CaptureAsync(work, Review(work), default);
        database.Clock.UtcNow = database.Clock.UtcNow.AddMinutes(16);
        await using (var db = database.Open())
        {
            if (revision)
                await db.DictionaryComponentStates.ExecuteUpdateAsync(set =>
                    set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + 1));
            else
                await db.WordSenses.ExecuteUpdateAsync(set => set.SetProperty(item => item.UsageNote, "context changed"));
        }
        var resumed = new EfDictionaryAiRuntimeStore(database.Options, database.Clock, new(true));
        await resumed.EnqueueAsync([work.LexemeId!.Value], default);
        Assert.NotNull(await resumed.AcquireNextAsync(database.Clock.UtcNow.AddMinutes(3), default));
        await using var check = database.Open();
        var proposal = await check.DictionaryCorrectionProposals.SingleAsync();
        Assert.Equal(DictionaryCorrectionStatus.Stale, proposal.Status);
        Assert.Equal(DictionaryCorrectionStaleReason.CanonicalContextChanged, proposal.StaleReasonCode);
        Assert.NotNull(proposal.StaleAtUtc);
        Assert.Single(await check.DictionaryCorrectionProposalRevisions.ToArrayAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("content")]
    [InlineData("lease")]
    [InlineData("deadline")]
    public async Task ChangedOrExpiredWorkCannotCapture(string change)
    {
        var (database, store, work) = await SetupAsync();
        var review = Review(work);
        await using var db = database.Open();
        if (change == "content")
            await db.WordSenses.ExecuteUpdateAsync(set => set.SetProperty(item => item.UsageNote, "changed in flight"));
        else database.Clock.UtcNow = database.Clock.UtcNow.AddSeconds(change == "lease" ? 121 : 181);
        Assert.Equal("stale_context", (await store.CaptureAsync(work, review, default)).Status);
        Assert.Empty(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Empty(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("dictionary_correction_proposals", false)]
    [InlineData("dictionary_correction_proposal_revisions", false)]
    [InlineData("dictionary_ai_work_items", true)]
    public async Task FaultAfterEachWriteGroupRollsBackCaptureAndWorkCompletion(string table, bool update)
    {
        var (database, store, work) = await SetupAsync();
        var review = Review(work);
        var before = await StatesAsync(database);
        if (update) database.Fault.FailAfterUpdate = table;
        else database.Fault.FailAfterTable = table;
        try
        {
            var result = await store.CaptureAsync(work, review, default);
            Assert.Equal("unavailable", result.Status);
        }
        catch (InvalidOperationException exception)
        {
            Assert.StartsWith("Injected failure", exception.Message);
        }
        await using var db = database.Open();
        Assert.Empty(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Empty(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
        Assert.Equal(DictionaryAiWorkStatus.InProgress, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
        Assert.Equal(before, await StatesAsync(database));
        Assert.Equal("stored", (await store.CaptureAsync(work, review, default)).Status);
    }

    [DictionaryPostgresFact]
    public async Task CapacityIncludesStaleHistoryAndBlocksBeforePaidWork()
    {
        var (database, store, work) = await SetupAsync();
        await store.CaptureAsync(work, Review(work), default);
        database.Clock.UtcNow = database.Clock.UtcNow.AddMinutes(16);
        await using (var db = database.Open())
        {
            var template = await db.DictionaryCorrectionProposals.SingleAsync();
            var revision = await db.DictionaryCorrectionProposalRevisions.SingleAsync();
            template.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, database.Clock.UtcNow);
            for (var index = 1; index < DictionaryCorrectionContract.MaximumAggregates; index++)
            {
                var parent = new DictionaryCorrectionProposal(template.WordLexemeId, template.ReferenceLanguageId,
                    template.OperationKind, template.BaseSnapshot, database.Clock.UtcNow);
                parent.AddObservation(Guid.NewGuid(), work.Permit.WorkItemId, revision.ProposalPayload,
                    revision.ProviderId, revision.ConfiguredModel, null, revision.PromptVersion,
                    revision.ProviderSchemaVersion, revision.ProfileVersion, revision.LimitsVersion, database.Clock.UtcNow);
                parent.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, database.Clock.UtcNow);
                db.DictionaryCorrectionProposals.Add(parent);
            }
            await db.SaveChangesAsync();
        }
        var resumed = new EfDictionaryAiRuntimeStore(database.Options, database.Clock, new(true));
        await resumed.EnqueueAsync([work.LexemeId!.Value], default);
        Assert.Null(await resumed.AcquireNextAsync(database.Clock.UtcNow.AddMinutes(3), default));
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => resumed.AcquireAsync(
            Request, Candidate, "grammar_morphology", database.Clock.UtcNow.AddMinutes(3), default));
        Assert.Equal("correction_queue_full", failure.ReasonCode);
        await using var check = database.Open();
        Assert.Equal(1000, await check.DictionaryCorrectionProposals.CountAsync());
        Assert.Equal(1000, await check.DictionaryCorrectionProposalRevisions.CountAsync());
        Assert.Single(await check.DictionaryAiWorkItems.ToArrayAsync());
    }

    [DictionaryPostgresFact]
    public async Task RealDatabaseMatchesApprovedCountsAndJsonbChecksRejectInvalidShapes()
    {
        var (database, store, work) = await SetupAsync();
        await store.CaptureAsync(work, Review(work), default);
        await using var db = database.Open();
        Assert.Equal(393, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::integer AS "Value" FROM information_schema.columns
            WHERE table_schema='public' AND table_name <> '__EFMigrationsHistory'
            """).SingleAsync());
        Assert.Equal(79, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::integer AS "Value" FROM pg_constraint
            WHERE contype='f' AND connamespace='public'::regnamespace
            """).SingleAsync());
        Assert.Equal(79, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::integer AS "Value" FROM pg_constraint
            WHERE contype='c' AND connamespace='public'::regnamespace
            """).SingleAsync());
        Assert.Equal(89, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::integer AS "Value" FROM pg_index index_row JOIN pg_class item
            ON item.oid=index_row.indrelid JOIN pg_namespace schema_row ON schema_row.oid=item.relnamespace
            WHERE schema_row.nspname='public' AND item.relname <> '__EFMigrationsHistory' AND NOT index_row.indisprimary
            """).SingleAsync());
        Assert.Equal(13, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::integer AS "Value" FROM pg_index index_row JOIN pg_class item
            ON item.oid=index_row.indrelid JOIN pg_namespace schema_row ON schema_row.oid=item.relnamespace
            WHERE schema_row.nspname='public' AND index_row.indisunique AND index_row.indpred IS NOT NULL
            """).SingleAsync());
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_correction_proposals SET base_snapshot='[]'::jsonb"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_correction_proposal_revisions SET revision_number=5"));
    }

    [DictionaryPostgresFact]
    public async Task UsableSearchDoesNotExposeReviewAndBackgroundServiceNeverCommitsPlausibleAdditions()
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await database.SeedAsync();
        await using var db = database.Open();
        var store = new EfDictionaryAiRuntimeStore(database.Options, database.Clock, new(true));
        var provider = new ReviewProvider(store);
        var service = new DictionaryCoreCoverageService(store, store, provider, database.Clock, new(true));
        var canonical = new EfDictionaryLookupService(db, new FakeCurrentUserService());
        var resolution = new DictionaryResolutionService(canonical, database.Clock, new(256, "de-verb-v1"), null, service);
        Assert.Equal("resolved", (await resolution.ResolveAsync(Request)).Status);
        Assert.Equal(0, provider.Calls);
        Assert.True(await service.ProcessNextAsync(default));
        Assert.Equal(1, provider.Calls);
        Assert.Equal("resolved", (await resolution.ResolveAsync(new("go", "en", "de", "en"))).Status);
        Assert.False(await service.ProcessNextAsync(default));
        Assert.Equal(1, provider.Calls);
        Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Single(await db.WordSenses.ToArrayAsync());
        Assert.Single(await db.SenseTranslations.ToArrayAsync());
        Assert.Empty(await db.DictionarySources.ToArrayAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("grammar_morphology", false)]
    [InlineData("grammar_morphology", true)]
    [InlineData("pronunciation", false)]
    [InlineData("pronunciation", true)]
    public async Task FlagOnlyGrammarAndIpaAreBoundToRealTargetsWithoutReplacementText(string stage, bool identity)
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await database.SeedAsync();
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.Include(item => item.Word).SingleAsync();
            db.WordForms.Add(lexeme.AddForm("present_3sg", "geht"));
            db.Pronunciations.Add(lexeme.AddPronunciation("gehen", lexeme.Word.LanguageId, ipa: "[ˈɡeːən]"));
            await db.SaveChangesAsync();
            if (identity)
                await db.WordLexemes.ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson,
                    "{\"lexiloopIdentity\":{\"profileVersion\":\"de-verb-lexical-identity-v1\",\"variantCode\":\"simple\"}}"));
        }
        var store = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        DictionaryAiStageWork? work;
        if (identity)
        {
            var candidate = Assert.Single(await store.DiscoverIdentityAsync(Request, default));
            work = await store.AcquireIdentityAsync(Request, candidate, stage, database.Clock.UtcNow.AddMinutes(3), default);
        }
        else work = await store.AcquireAsync(Request, Candidate, stage, database.Clock.UtcNow.AddMinutes(3), default);
        Assert.NotNull(work);
        var body = work.Request is DictionaryAiIdentityStageRequest wrapped ? wrapped.LegacyRequest : work.Request;
        object result = body switch
        {
            DictionaryAiGrammarRequest grammar => new DictionaryAiGrammarResult(work.Scope.SchemaVersion, stage, "completed",
                new([], grammar.ExistingData.GrammarProfiles.Select(item => item.Reference).ToArray(), [], new([], [], [], [])),
                [new(grammar.ExistingData.Forms[0].Reference, "grammar_mismatch", null, null)], null),
            DictionaryAiPronunciationRequest pronunciation => new DictionaryAiPronunciationResult(work.Scope.SchemaVersion,
                stage, "completed", new([], []),
                [new(pronunciation.ExistingData.Pronunciations[0].Reference, "pronunciation_mismatch", null, null)], null),
            _ => throw new InvalidOperationException()
        };
        var review = Assert.IsType<DictionaryAiReviewRequired>(new DictionaryCorrectionContract().Classify(work,
            result, DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));
        Assert.Equal("stored", (await store.CaptureAsync(work, review, default)).Status);
        await using var check = database.Open();
        var revision = await check.DictionaryCorrectionProposalRevisions.SingleAsync();
        using var payload = JsonDocument.Parse(revision.ProposalPayload);
        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("suggestions")[0].GetProperty("proposedText").ValueKind);
        Assert.Equal("geht", (await check.WordForms.SingleAsync()).FormText);
        Assert.Equal("[ˈɡeːən]", (await check.Pronunciations.SingleAsync()).Ipa);
        Assert.Empty(await check.DictionarySources.ToArrayAsync());
    }

    private static async Task<(DictionaryRuntimeTestDatabase Database, EfDictionaryAiRuntimeStore Store,
        DictionaryAiStageWork Work)> SetupAsync(bool identity = false)
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await database.SeedAsync();
        await using var db = database.Open();
        if (identity)
        {
            await db.WordLexemes.ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson,
                "{\"lexiloopIdentity\":{\"profileVersion\":\"de-verb-lexical-identity-v1\",\"variantCode\":\"simple\"}}"));
        }
        var store = new EfDictionaryAiRuntimeStore(database.Options, database.Clock, new(true, 6, identity ? "v2" : "v1"));
        var id = await db.WordLexemes.Select(item => item.Id).SingleAsync();
        await store.EnqueueAsync([id], default);
        var work = await store.AcquireNextAsync(database.Clock.UtcNow.AddMinutes(3), default);
        return (database, store, Assert.IsType<DictionaryAiStageWork>(work));
    }

    private static DictionaryAiReviewRequired Review(DictionaryAiStageWork work, Guid? captureId = null,
        string proposedText = "sich fortbewegen")
    {
        var request = (DictionaryCoreCoverageRequest)(work.Request is DictionaryAiIdentityStageRequest identity
            ? identity.LegacyRequest : work.Request);
        var result = DictionaryCoreCoverageTests.Result(request, true);
        result = result with { SchemaVersion = work.Scope.SchemaVersion,
            Data = result.Data! with { AcceptedSenseRefs = [] },
            CorrectionProposals = [new(request.ExistingData.Senses[0].Reference, "meaning_mismatch", proposedText, "de")] };
        return Assert.IsType<DictionaryAiReviewRequired>(new DictionaryCorrectionContract().Classify(
            work, result, DictionaryCorrectionContractTests.Provenance, captureId ?? Guid.NewGuid()));
    }

    private static async Task<string> StatesAsync(DictionaryRuntimeTestDatabase database)
    {
        await using var db = database.Open();
        return JsonSerializer.Serialize(await db.DictionaryComponentStates.AsNoTracking().OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.CoverageStatus, item.ReviewStatus, item.ContentRevision,
                item.ReviewedRevision, item.CompletenessProfileVersion, item.LastReviewedAtUtc, item.NextReviewAtUtc,
                item.LastReviewSourceId, item.UpdatedAtUtc }).ToArrayAsync());
    }

    [DictionaryPostgresFact]
    public async Task UncertainCommitIsOnlyReportedStoredAfterCommittedIdempotentReread()
    {
        var (database, original, oldWork) = await SetupAsync();
        await original.FinishAsync(oldWork, "fixture_retry", default);
        database.Clock.UtcNow = database.Clock.UtcNow.AddMinutes(16);
        var fault = new CommitFault();
        var options = new DbContextOptionsBuilder<LexiLoop.Infrastructure.Persistence.LexiLoopDbContext>(database.Options)
            .AddInterceptors(fault).Options;
        var store = new EfDictionaryAiRuntimeStore(options, database.Clock, new(true));
        await store.EnqueueAsync([oldWork.LexemeId!.Value], default);
        var work = (await store.AcquireNextAsync(database.Clock.UtcNow.AddMinutes(3), default))!;
        var review = Review(work);
        fault.Armed = true;
        var result = await store.CaptureAsync(work, review, default);
        Assert.Equal("duplicate", result.Status);
        Assert.False(fault.Armed);
        await using var db = database.Open();
        Assert.Equal(result.RevisionId, (await db.DictionaryCorrectionProposalRevisions.SingleAsync()).Id);
        Assert.Equal("correction_required", (await db.DictionaryAiWorkItems.SingleAsync(item =>
            item.Id == work.Permit.WorkItemId)).LastFailureCode);
        Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Equal(result, await store.CaptureAsync(work, review, default));
    }

    private sealed class CommitFault : DbTransactionInterceptor
    {
        internal bool Armed;

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Armed)
            {
                Armed = false;
                throw new Npgsql.NpgsqlException("Injected uncertain commit acknowledgement.");
            }
            return Task.CompletedTask;
        }
    }

    private sealed class ReviewProvider(EfDictionaryAiRuntimeStore store) : IDictionaryCoreCoverageProvider, IDictionaryAiReviewProvider
    {
        internal int Calls;
        public Task<DictionaryCoreCoverageResult> AssessAsync(DictionaryCoreCoverageRequest request,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Review dispatch required.");

        public async Task<DictionaryAiStageOutcome> ExecuteForReviewAsync(DictionaryAiStageWork work, CancellationToken cancellationToken)
        {
            var permit = await store.GetPermitAsync(work.Scope, cancellationToken)
                ?? throw new DictionaryAiProviderException("work_not_owned");
            await store.RecordAttemptAsync(work.Scope, permit, cancellationToken);
            Calls++;
            return Review(work);
        }
    }
}
