using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryRuntimeTests
{
    [Fact]
    public void RuntimeIntegrationDoesNotChangeTheApprovedMigrationModel()
    {
        using var db = new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=design_only;Username=design_only;Timeout=1").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [DictionaryPostgresFact]
    public async Task ColdSearchCommitsRosterThenAtomicCoreAcrossFreshScopesAndReusesSuccess()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        Assert.Equal("admitted", start.Admission);
        await rig.ProcessAsync();
        await using (var db = rig.Database.Open())
        {
            Assert.Single(await db.DictionaryQueryCandidates.ToArrayAsync());
            Assert.Empty(await db.Words.ToArrayAsync());
        }
        await rig.ProcessAsync();
        await using (var db = rig.Database.Open())
        {
            Assert.Single(await db.WordLexemes.ToArrayAsync());
            Assert.Single(await db.WordSenses.ToArrayAsync());
            Assert.Empty(await db.SenseTranslations.ToArrayAsync());
        }
        await rig.DrainAsync();
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Equal("page_ready", read.Status);
        Assert.Single(read.Matches);
        Assert.Equal("ready", read.Progress!.SupportedCoreState);
        Assert.Equal("exhausted", read.Progress.DiscoveryState);
        var calls = rig.Calls.Count;
        var reused = await rig.StartAsync();
        Assert.Equal("reused", reused.Admission);
        Assert.Single(reused.Matches);
        Assert.Equal(calls, rig.Calls.Count);
        await using var verify = rig.Database.Open();
        Assert.All(await verify.DictionaryQueryAttempts.ToArrayAsync(), item => Assert.Equal(DictionaryQueryAttemptState.Settled, item.State));
        Assert.Empty(await verify.UserMeanings.ToArrayAsync());
    }

    [DictionaryPostgresFact]
    public async Task FiveOwnerReverseSearchPagesWithoutResetAndReturnsStableMembership()
    {
        await using var rig = await Rig.CreateAsync(["gehen", "fahren", "fliegen", "reisen", "laufen"]);
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Equal(5, read.Matches.Count);
        Assert.All(rig.SentAt, sent => Assert.True(rig.SentAt.Count(other => other >= sent && other < sent.AddSeconds(60)) <= 20));
        Assert.Equal("ready", read.Progress!.SupportedCoreState);
        await using var db = rig.Database.Open();
        Assert.Equal(2, await db.DictionaryQueryPages.CountAsync());
        Assert.Equal(5, await db.DictionaryQueryCandidates.CountAsync());
        Assert.True(read.Progress.Budget.SettledUsd > 0);
        var first = await rig.ReadAsync(start.OperationId.Value, new(start.OperationId.Value, read.Progress.ResultRevision, 0, 2));
        Assert.Equal(2, first.Matches.Count);
        Assert.NotNull(first.NextCursor);
        var second = await rig.ReadAsync(start.OperationId.Value, first.NextCursor);
        Assert.Equal(2, second.Matches.Count);
        Assert.Empty(first.Matches.Select(item => item.Lexeme.Id).Intersect(second.Matches.Select(item => item.Lexeme.Id)));
    }

    [DictionaryPostgresFact]
    public async Task UnknownGenerationRetainsReservationAndStopsAllocationWithoutCanonicalRows()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.FailGeneration = true;
        var start = await rig.StartAsync();
        await rig.ProcessAsync();
        await using var db = rig.Database.Open();
        var generation = await db.DictionaryQueryAttempts.SingleAsync(item => item.RequestKind == DictionaryQueryRequestKind.Generation);
        Assert.Equal(DictionaryQueryAttemptState.Unknown, generation.State);
        Assert.True(generation.ReservedUsd > 0);
        Assert.Null(generation.ActualUsd);
        Assert.False(rig.Allocation.IsActive);
        Assert.Empty(await db.Words.ToArrayAsync());
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Equal("suspended", read.Progress!.ExecutionState);
        Assert.True(read.Progress.Budget.AllocationStopped);
    }

    [DictionaryPostgresFact]
    public async Task ReadIsReadOnlyAndStaleContextReturnsCanonicalFallbackWithoutNewWork()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var beforeCalls = rig.Calls.Count;
        await using var db = rig.Database.Open();
        var word = new Word("fahren", await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync());
        var part = await db.PartsOfSpeech.Where(item => item.Code == "verb").Select(item => item.Id).SingleAsync();
        var owner = word.AddLexeme(part, featuresJson: """{"lexiloopIdentity":{"profileVersion":"de-verb-lexical-identity-v1","variantCode":"simple"}}""");
        owner.AddSense(word.LanguageId, "sich mit einem Fahrzeug bewegen")
            .AddTranslation(await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync(), "go");
        db.Words.Add(word);
        await db.SaveChangesAsync();
        var rows = await db.DictionaryQueryJobs.CountAsync();
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Equal("snapshot_stale", read.Status);
        Assert.Equal(2, read.Matches.Count);
        Assert.Null(read.NextCursor);
        Assert.Equal(rows, await db.DictionaryQueryJobs.CountAsync());
        Assert.Equal(beforeCalls, rig.Calls.Count);
    }

    [DictionaryPostgresFact]
    public async Task InflectedInputBindsTheLemmaAndReturnsTheOriginalFormQuery()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.Request = new("geht", "de", "de", "en");
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var result = await rig.ReadAsync(start.OperationId!.Value);
        var match = Assert.Single(result.Matches);
        Assert.Equal("gehen", match.Word.Text);
        Assert.Equal("inflected_form", match.MatchType);
        Assert.Equal("geht", match.MatchedText);
        Assert.Single(match.MatchedFormIds);
    }

    [DictionaryPostgresFact]
    public async Task HomographsRetainDistinctCanonicalOwnersAcrossWorkerScopes()
    {
        await using var rig = await Rig.CreateAsync(["umfahren", "umfahren"]);
        rig.Request = new("umfahren", "de", "de", "en");
        rig.Variants = ["separable_prefix_stress", "inseparable_stem_stress"];
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var result = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(2, result.Matches.Select(item => item.Lexeme.Id).Distinct().Count());
        await using var db = rig.Database.Open();
        Assert.Single(await db.Words.ToArrayAsync());
        Assert.Equal(2, await db.WordLexemes.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task UnsupportedRosterEntriesAreRetainedWithoutCanonicalCoercion()
    {
        await using var rig = await Rig.CreateAsync(["gehen", "Haus"]);
        rig.UnsupportedLast = true;
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var result = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Single(result.Matches);
        Assert.Equal(1, result.Progress!.UnsupportedCandidateCount);
        Assert.Equal(1, result.Progress.SupportedCandidateCount);
        await using var db = rig.Database.Open();
        Assert.Equal(DictionaryQueryCandidateState.Unsupported,
            (await db.DictionaryQueryCandidates.SingleAsync(item => item.PartOfSpeechCode == "noun")).State);
        Assert.False(await db.Words.AnyAsync(item => item.Text == "Haus"));
    }

    [DictionaryPostgresFact]
    public async Task MalformedOwnedSenseStageSettlesBillingButCreatesNoCanonicalRows()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.MalformedSense = true;
        await rig.StartAsync();
        await rig.DrainAsync("invalid_candidate");
        await using var db = rig.Database.Open();
        Assert.Empty(await db.Words.ToArrayAsync());
        var attempts = await db.DictionaryQueryAttempts.Where(item => item.RequestKind == DictionaryQueryRequestKind.Generation).ToArrayAsync();
        Assert.Equal(2, attempts.Length);
        Assert.All(attempts, item => Assert.Equal(DictionaryQueryAttemptState.Settled, item.State));
        Assert.All(attempts, item => Assert.NotNull(item.ActualUsd));
    }

    [DictionaryPostgresFact]
    public async Task LaterTranslationFailurePreservesEarlierAtomicSenseWithoutPublishingUsability()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.FailStage = "translation_completion";
        var start = await rig.StartAsync();
        await rig.ProcessAsync();
        await rig.ProcessAsync();
        await rig.ProcessAsync();
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Empty(read.Matches);
        Assert.Null(read.Progress!.CoreCompletedAtUtc);
        Assert.Null(read.Progress.FirstUsableAtUtc);
        await using var db = rig.Database.Open();
        Assert.Single(await db.WordSenses.ToArrayAsync());
        Assert.Empty(await db.SenseTranslations.ToArrayAsync());
    }

    [DictionaryPostgresFact]
    public async Task PendingCorrectionPreservesCanonicalContentAndBlocksWholeAssessment()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.ProposeCorrection = true;
        var start = await rig.StartAsync();
        await rig.DrainAsync("pending_review");
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.Single(read.Matches);
        await using var db = rig.Database.Open();
        Assert.Equal("sich bewegen", (await db.WordSenses.SingleAsync()).DefinitionText);
        Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync());
        Assert.Single(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
        Assert.Null((await db.DictionaryQueryOperations.SingleAsync()).NextDiscoveryReviewAtUtc);
        Assert.DoesNotContain(await db.DictionaryComponentStates.ToArrayAsync(),
            item => item.ReviewStatus == DictionaryComponentReviewStatus.AiReviewed);
    }

    [DictionaryPostgresFact]
    public async Task ExplicitOptionalReopensOnceWithoutResettingRootExpiryOrAllocation()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        await rig.DrainAsync();
        var before = await rig.ReadAsync(start.OperationId!.Value);
        await rig.Store().RequestOptionalAsync(start.OperationId.Value, ["grammar_morphology", "lexical_relations", "pronunciation"], default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rig.Store().RequestOptionalAsync(start.OperationId.Value, ["pronunciation"], default));
        await rig.DrainAsync();
        var after = await rig.ReadAsync(start.OperationId.Value);
        Assert.Equal(before.Progress!.ExpiresAtUtc, after.Progress!.ExpiresAtUtc);
        Assert.NotNull(after.Progress.OptionalCompletedAtUtc);
        Assert.NotNull(after.Progress.CoreCompletedAtUtc);
        await using var db = rig.Database.Open();
        Assert.Single(await db.WordGrammarProfiles.ToArrayAsync());
        Assert.Single(await db.Pronunciations.ToArrayAsync());
        Assert.Equal(3, await db.DictionaryQueryJobs.CountAsync(item => item.Purpose == DictionaryQueryJobPurpose.Optional
            && item.State == DictionaryQueryJobState.Completed));
    }

    [DictionaryPostgresFact]
    public async Task QueryAndOwnerReviewReuseAreIndependentAndAssessmentDoesNotRediscover()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        await rig.StartAsync();
        await rig.DrainAsync();
        await using var db = rig.Database.Open();
        await db.DictionaryComponentStates.ExecuteUpdateAsync(set =>
            set.SetProperty(item => item.NextReviewAtUtc, rig.Clock.UtcNow.AddSeconds(-1)));
        var calls = rig.Calls.Count;
        var start = await rig.StartAsync();
        Assert.Equal("admitted", start.Admission);
        Assert.Equal("not_requested", start.Progress!.DiscoveryState);
        await rig.DrainAsync();
        Assert.Equal(2, rig.Calls.Count - calls);
        Assert.All(rig.Calls.Skip(calls), item => Assert.Equal(DictionaryCoreCoverageDiagnosticsContract.SchemaVersion,
            JsonNode.Parse(item["input"]!.GetValue<string>())!["schemaVersion"]!.GetValue<string>()));
    }

    [DictionaryPostgresFact]
    public async Task OperatorCancellationRevokesDispatchButAllowsExactlyOneLateTruthfulSettlement()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        await rig.ProcessAsync();
        var store = rig.Store();
        var work = await store.AcquireQueryJobAsync(default);
        Assert.NotNull(work);
        var count = await store.PrepareCountAsync(work.Scope, work.Permit, default);
        using (await store.DispatchAsync(count, default)) { }
        await store.SettleCountAsync(count, 100, default);
        var attempt = await store.PrepareGenerationAsync(work.Scope, work.Permit, count, 100, 8192, default);
        using (await store.DispatchAsync(attempt, default)) { }
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => store.DispatchAsync(attempt, default));
        await rig.Store().CancelAsync(start.OperationId!.Value, default);
        Assert.Null(await store.GetPermitAsync(work.Scope));
        await store.SettleGenerationAsync(attempt, 100, 10, 0, 0.000015m, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SettleGenerationAsync(attempt, 100, 10, 0, 0.000015m, default));
        await store.FinishQueryJobAsync(work, "cancelled", default);
        var read = await rig.ReadAsync(start.OperationId.Value);
        Assert.Equal("suspended", read.Progress!.ExecutionState);
        Assert.Empty(read.Matches);
    }

    [DictionaryPostgresFact]
    public async Task AConcurrentWorkerCannotAcquireTheSamePaidJob()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        await rig.StartAsync();
        var first = rig.Store();
        var second = rig.Store();
        var work = await first.AcquireQueryJobAsync(default);
        Assert.NotNull(work);
        Assert.Null(await second.AcquireQueryJobAsync(default));
        Assert.Empty(rig.Calls);
        await first.FinishQueryJobAsync(work, "cancelled", default);
    }

    [DictionaryPostgresFact]
    public async Task EntryClockExpiryAndInvalidCursorCannotAuthorizeNewWork()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        var invalid = await rig.ReadAsync(start.OperationId!.Value, new(start.OperationId.Value, 1, 0));
        Assert.Equal("invalid_cursor", invalid.Status);
        rig.Clock.Now = rig.Clock.Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds + 1);
        Assert.Null(await rig.Store().AcquireQueryJobAsync(default));
        Assert.Empty(rig.Calls);
        var read = await rig.ReadAsync(start.OperationId.Value);
        Assert.Equal("closed", read.Progress!.ExecutionState);
        Assert.Equal("deadline_exceeded", read.Progress.SafeReasonCode);
    }

    [DictionaryPostgresFact]
    public async Task CompatibleStartsCoalesceAndDistinctQueriesCannotResetTheActiveBudget()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var starts = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => rig.StartAsync()));
        Assert.Single(starts, item => item.Admission == "admitted");
        Assert.Single(starts.Select(item => item.OperationId).Distinct());
        rig.Request = new("fahren", "de", "de", "en");
        var other = await rig.StartAsync();
        Assert.Equal("not_admitted", other.Admission);
        Assert.Equal("queue_capacity", other.ReasonCode);
        Assert.Empty(rig.Calls);
    }

    [DictionaryPostgresFact]
    public async Task StartupQuietPeriodPrecedesAdmissionAndDoesNotConsumeTheRootClock()
    {
        await using var rig = await Rig.CreateAsync(["gehen"], false);
        var rejected = await rig.StartAsync();
        Assert.Equal("not_admitted", rejected.Admission);
        Assert.Equal("provider_suspended", rejected.ReasonCode);
        rig.Clock.Now = rig.Clock.Now.AddSeconds(9);
        Assert.Equal("not_admitted", (await rig.StartAsync()).Admission);
        rig.Clock.Now = rig.Clock.Now.AddSeconds(1);
        var admitted = await rig.StartAsync();
        Assert.Equal("admitted", admitted.Admission);
        Assert.Equal(rig.Clock.UtcNow, admitted.Progress!.RequestedAtUtc);
        Assert.Equal(rig.Clock.UtcNow.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), admitted.Progress.ExpiresAtUtc);
        Assert.Empty(rig.Calls);
    }

    [DictionaryPostgresFact]
    public async Task InterruptedAllocationCannotRestartAsFreshPaidWork()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        await rig.Gate.DisposeAsync();
        await using var restarted = new DictionaryQueryDispatchGate(rig.Clock);
        var store = new EfDictionaryAiRuntimeStore(rig.Database.Options, rig.Clock,
            new(ProtocolVersion: "v2"), new(true), rig.Allocation, restarted, rig.Limiter, new FakeCurrentUserService());
        Assert.Null(await store.AcquireQueryJobAsync(default));
        Assert.False(rig.Allocation.IsActive);
        Assert.Empty(rig.Calls);
        var read = await rig.ReadAsync(start.OperationId!.Value);
        Assert.True(read.Progress!.Budget.AllocationStopped);
        Assert.Equal("closed", read.Progress.ExecutionState);
    }

    [DictionaryPostgresFact]
    public async Task FirstCoreFailureRollsBackOwnerSensesAndBindingTogether()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        await rig.StartAsync();
        await rig.ProcessAsync();
        rig.Database.Fault.FailAfterTable = "word_senses";
        await Assert.ThrowsAsync<DbUpdateException>(() => rig.ProcessAsync());
        await using var db = rig.Database.Open();
        Assert.Empty(await db.Words.ToArrayAsync());
        Assert.Empty(await db.WordLexemes.ToArrayAsync());
        Assert.Empty(await db.WordSenses.ToArrayAsync());
        Assert.Null((await db.DictionaryQueryCandidates.SingleAsync()).WordLexemeId);
    }

    [DictionaryPostgresFact]
    public async Task SharedDiscoveryInputIsChargedAgainToEveryOwnerStageWithoutBudgetReset()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        rig.CountedInputTokens = 16384;
        await rig.StartAsync();
        await rig.DrainAsync("chain_budget_limit");
        await using var db = rig.Database.Open();
        Assert.Equal(3, await db.DictionaryQueryAttempts.CountAsync(item => item.RequestKind == DictionaryQueryRequestKind.Generation));
        Assert.Null((await db.DictionaryQueryOperations.SingleAsync()).NextDiscoveryReviewAtUtc);
        Assert.Equal(3, rig.Calls.Count(item => item.ContainsKey("max_output_tokens")));
    }

    [DictionaryPostgresFact]
    public async Task ExistingUnstartedAssessmentQueueDrainsThroughTheSameAccountedWorker()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        await rig.StartAsync();
        await rig.DrainAsync();
        await using var db = rig.Database.Open();
        await db.DictionaryComponentStates.ExecuteUpdateAsync(set =>
            set.SetProperty(item => item.NextReviewAtUtc, rig.Clock.UtcNow.AddSeconds(-1)));
        var owner = await db.WordLexemes.Select(item => item.Id).SingleAsync();
        await rig.Store().EnqueueAsync([owner], default);
        Assert.Single(await db.DictionaryAiWorkItems.Where(item => item.Status == DictionaryAiWorkStatus.Pending).ToArrayAsync());
        var calls = rig.Calls.Count;
        await rig.DrainAsync();
        Assert.Equal(2, rig.Calls.Count - calls);
        Assert.Single(await db.DictionaryAiWorkItems.Where(item => item.Status == DictionaryAiWorkStatus.Cancelled
            && item.LastFailureCode == "core_priority").ToArrayAsync());
        Assert.Equal(2, await db.DictionaryQueryOperations.CountAsync());
        Assert.Equal(14, await db.DictionaryQueryAttempts.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task HitCoalescesAnUnstartedLegacyAssessmentInsteadOfWaitingOnItself()
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        await rig.StartAsync();
        await rig.DrainAsync();
        await using var db = rig.Database.Open();
        await db.DictionaryComponentStates.ExecuteUpdateAsync(set =>
            set.SetProperty(item => item.NextReviewAtUtc, rig.Clock.UtcNow.AddSeconds(-1)));
        await rig.Store().EnqueueAsync([await db.WordLexemes.Select(item => item.Id).SingleAsync()], default);
        var start = await rig.StartAsync();
        Assert.Equal("admitted", start.Admission);
        await rig.DrainAsync();
        Assert.Empty(await db.DictionaryAiWorkItems.Where(item => item.Status == DictionaryAiWorkStatus.Pending).ToArrayAsync());
    }

    [DictionaryPostgresFact]
    public Task FifthPageCompletesEighteenOwnersWithoutResettingTheSameOperation() =>
        ColdOwnersCompleteWithinTheSameRootAsync(18);

    [DictionaryPostgresFact]
    public Task ThirtyThreeColdOwnersCompleteCoreAndAllOptionalWithoutResettingTheSameRoot() =>
        ColdOwnersCompleteWithinTheSameRootAsync(33);

    private static async Task ColdOwnersCompleteWithinTheSameRootAsync(int owners)
    {
        await using var rig = await Rig.CreateAsync(Enumerable.Range(1, owners).Select(number => "verb" + number).ToArray());
        await rig.StartAsync();
        await rig.DrainAsync(jobsPerWindow: 10);
        await using var db = rig.Database.Open();
        Assert.Equal((owners + 3) / 4, await db.DictionaryQueryPages.CountAsync());
        Assert.Equal(owners, await db.DictionaryQueryCandidates.CountAsync());
        Assert.NotNull((await db.DictionaryQueryOperations.SingleAsync()).NextDiscoveryReviewAtUtc);
        var operation = await db.DictionaryQueryOperations.SingleAsync();
        var expiry = operation.ExpiresAtUtc;
        await rig.Store().RequestOptionalAsync(operation.Id,
            ["grammar_morphology", "lexical_relations", "pronunciation"], default);
        await rig.DrainAsync(jobsPerWindow: 10);
        var enriched = await rig.ReadAsync(operation.Id);
        Assert.NotNull(enriched.Progress!.OptionalCompletedAtUtc);
        Assert.True(enriched.Progress.OptionalCompletedAtUtc <= enriched.Progress.OptionalDeadlineAtUtc);
        Assert.Equal(expiry, enriched.Progress.ExpiresAtUtc);
        Assert.All(rig.SentAt, sent => Assert.True(rig.SentAt.Count(other =>
            other >= sent && other < sent.AddSeconds(60)) <= 20));
        Assert.Equal(owners * 3, await db.DictionaryQueryJobs.CountAsync(item =>
            item.Purpose == DictionaryQueryJobPurpose.Optional && item.State == DictionaryQueryJobState.Completed));
        rig.Clock.Now = rig.Clock.Now.AddMinutes(16);
        var repeated = await rig.StartAsync();
        Assert.Equal("reused", repeated.Admission);
        Assert.Equal(operation.Id, repeated.OperationId);
        Assert.Equal(1, await db.DictionaryQueryOperations.CountAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("lexiloop-ai-query-operation-limits-v3")]
    [InlineData("lexiloop-ai-query-operation-limits-v3-r2")]
    [InlineData("lexiloop-ai-query-operation-limits-v3-r3")]
    public async Task LegacyRootIsReadCancelOnlyAndNeverDispatchesOrReusesR2Freshness(string limitsVersion)
    {
        await using var rig = await Rig.CreateAsync(["gehen"]);
        var start = await rig.StartAsync();
        await using var db = rig.Database.Open();
        await db.DictionaryQueryOperations.ExecuteUpdateAsync(set =>
            set.SetProperty(item => item.LimitsVersion, limitsVersion)
                .SetProperty(item => item.ExpiresAtUtc, rig.Clock.UtcNow.AddSeconds(900)));
        Assert.False(await rig.ProcessAsync());
        Assert.Empty(rig.Calls);
        Assert.Equal("snapshot_stale", (await rig.ReadAsync(start.OperationId!.Value)).Status);
        Assert.Equal("not_admitted", (await rig.StartAsync()).Admission);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Store()
            .RequestOptionalAsync(start.OperationId.Value, ["pronunciation"], default));
        await rig.Store().CancelAsync(start.OperationId.Value, default);
        var root = await db.DictionaryQueryOperations.AsNoTracking().SingleAsync();
        Assert.Equal(limitsVersion, root.LimitsVersion);
        Assert.Equal(DictionaryQueryExecutionState.Closed, root.ExecutionState);
        Assert.Equal("cancelled", root.LastFailureCode);
        Assert.Empty(rig.Calls);
        Assert.Empty(await db.DictionaryQueryAttempts.ToArrayAsync());
    }

    private sealed class Clock : TimeProvider, IDateTimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public DateTime UtcNow => Now.UtcDateTime;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Rig : IAsyncDisposable
    {
        internal readonly DictionaryRuntimeTestDatabase Database;
        internal readonly Clock Clock = new();
        internal readonly DictionaryQueryDispatchGate Gate;
        internal readonly OpenAiDictionaryCallLimiter Limiter;
        internal readonly OpenAiDictionaryRunBudget RunBudget = new(1m);
        internal readonly OpenAiDictionaryQueryAllocation Allocation;
        internal readonly List<JsonObject> Calls = [];
        internal int CountedInputTokens = 100;
        internal readonly List<DateTimeOffset> SentAt = [];
        internal bool FailGeneration;
        internal bool MalformedSense;
        internal bool UnsupportedLast;
        internal bool ProposeCorrection;
        internal string[]? Variants;
        internal string? FailStage;
        private readonly string[] lemmas;
        private readonly OpenAiDictionaryTransport transport;
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        internal DictionaryResolutionRequest Request = new("go", "en", "de", "en");

        private Rig(DictionaryRuntimeTestDatabase database, string[] lemmas)
        {
            Database = database;
            this.lemmas = lemmas;
            Gate = new(Clock);
            Limiter = new(Clock);
            Allocation = new(RunBudget, true);
            transport = new(new HttpClient(new Handler(this)), () => "synthetic-query-test-credential");
        }

        internal static async Task<Rig> CreateAsync(string[] lemmas, bool warm = true)
        {
            var result = new Rig(await DictionaryRuntimeTestDatabase.CreateAsync(), lemmas);
            await using var db = result.Database.Open();
            Assert.False(await result.Gate.InitializeAsync(db, result.Allocation, result.Limiter, default));
            if (warm)
            {
                result.Clock.Now = result.Clock.Now.AddSeconds(61);
                Assert.True(result.Gate.Ready);
            }
            return result;
        }

        internal EfDictionaryAiRuntimeStore Store() => new(Database.Options, Clock,
            new(ProtocolVersion: "v2"), new(true), Allocation, Gate, Limiter, new FakeCurrentUserService());

        internal Task<DictionaryQueryStartResult> StartAsync()
        {
            var store = Store();
            return store.StartAsync(Request, Clock.UtcNow, default);
        }

        internal Task<DictionaryQueryReadResult> ReadAsync(Guid id, DictionaryQueryResultCursor? cursor = null) =>
            Store().ReadAsync(id, cursor, default);

        internal async Task<bool> ProcessAsync()
        {
            var store = Store();
            await using var db = Database.Open();
            var provider = new OpenAiDictionaryProvider(transport, Limiter, [store], true, Clock, RunBudget);
            var canonical = new EfDictionaryLookupService(db, new FakeCurrentUserService());
            var coordinator = new DictionaryAiCoordinator(store, canonical, provider, provider, provider,
                provider, provider, provider, Clock, new(false));
            return await coordinator.ProcessNextAsync(default);
        }

        internal async Task DrainAsync(string? expectedReason = null, int jobsPerWindow = 8)
        {
            for (var attempt = 0; attempt < 120; attempt++)
            {
                await ProcessAsync();
                await using var db = Database.Open();
                var root = await db.DictionaryQueryOperations.OrderByDescending(item => item.CreatedAtUtc).FirstAsync();
                if (root.ExecutionState is DictionaryQueryExecutionState.Closed or DictionaryQueryExecutionState.Suspended)
                {
                    Assert.Equal(expectedReason, root.LastFailureCode);
                    return;
                }
                Clock.Now = Clock.Now.AddSeconds(1);
                if (attempt % jobsPerWindow == jobsPerWindow - 1) Clock.Now = Clock.Now.AddSeconds(61);
            }
            throw new InvalidOperationException("The bounded test flow did not settle.");
        }

        private HttpResponseMessage Respond(JsonObject body, bool counting)
        {
            Calls.Add(body);
            SentAt.Add(Clock.Now);
            if (counting) return OpenAiDictionaryTestRig.Reply(JsonSerializer.Serialize(
                new { @object = "response.input_tokens", input_tokens = CountedInputTokens }, Json));
            if (FailGeneration) return OpenAiDictionaryTestRig.Reply("""{"error":{"code":"server_error"}}""", 500);
            var request = JsonNode.Parse(body["input"]!.GetValue<string>())!.AsObject();
            var schema = request["schemaVersion"]!.GetValue<string>();
            var stage = request["stage"]!.GetValue<string>();
            object result;
            if (schema == DictionaryAiCoreQualityContract.SchemaVersion)
                result = new DictionaryAiCoreQualityResult(schema, stage, "completed",
                    new(request["candidates"]!.AsArray().Select(item => new DictionaryAiCoreQualityAssessment(
                        item!["reference"]!.GetValue<string>(), "pass", [], null)).ToArray()), [], null);
            else if (schema == DictionaryQueryDiscoveryContract.SchemaVersion)
            {
                var number = request["pageNumber"]!.GetValue<int>();
                var batch = lemmas.Skip((number - 1) * 4).Take(4).ToArray();
                var existing = request["existingData"]!.AsArray();
                var queryText = request["queryText"]!.GetValue<string>();
                var queryLanguage = request["queryLanguage"]!.GetValue<string>();
                result = new DictionaryQueryDiscoveryResult(schema, stage, "completed",
                    new("word", "page_" + number, number, number * 4 < lemmas.Length ? "more" : "exhausted",
                        batch.Select((lemma, index) => new DictionaryAiIdentityCandidate(lemma,
                            UnsupportedLast && (number - 1) * 4 + index == lemmas.Length - 1 ? "noun" : "verb", "word",
                            queryLanguage == "en" ? "reference_translation" : lemma == queryText ? "headword" : "inflected_form",
                            queryText, "candidate_" + (index + 1),
                            existing.FirstOrDefault(item => item!["lemma"]!.GetValue<string>() == lemma
                                && item["lexicalIdentity"]?["variantCode"]?.GetValue<string>() ==
                                    (Variants?[(number - 1) * 4 + index] ?? "simple"))?["reference"]?.GetValue<string>(),
                            UnsupportedLast && (number - 1) * 4 + index == lemmas.Length - 1 ? null
                                : new("de-verb-lexical-identity-v1", Variants?[(number - 1) * 4 + index] ?? "simple"))).ToArray()), [], null);
            }
            else
            {
                var senses = (request["existingData"]!["senses"] ?? request["existingData"]!["lexeme"]!["senses"])!.AsArray();
                if ((schema == DictionaryAiIdentityContract.CoverageSchema || schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion))
                    result = new DictionaryCoreCoverageResult(schema, stage, "completed",
                        new("assessed", senses.Select(item => item!["reference"]!.GetValue<string>()).ToArray(), [],
                            senses.SelectMany(item => item!["translations"]!.AsArray()).Select(item => item!["reference"]!.GetValue<string>()).ToArray(), []), [], null);
                else if (stage == "sense_inventory")
                    result = new DictionaryAiSenseInventoryResult(schema, stage, "completed",
                        new(senses.Select(item => item!["reference"]!.GetValue<string>()).ToArray(),
                            senses.Count == 0 ? [new("sich bewegen", "de", null, null, null)] : []), [], null);
                else if (stage == "translation_completion")
                    result = new DictionaryAiTranslationCompletionResult(schema, stage, "completed",
                        new(senses.SelectMany(item => item!["translations"]!.AsArray())
                            .Select(item => item!["reference"]!.GetValue<string>()).ToArray(),
                            senses.Where(item => item!["translations"]!.AsArray().Count == 0)
                                .Select(item => new DictionaryAiNewTranslation(item!["reference"]!.GetValue<string>(),
                                    "go", "en", null, null, null)).ToArray()), [], null);
                else if (stage == "grammar_morphology")
                {
                    var existingData = request["existingData"]!.AsObject();
                    result = new DictionaryAiGrammarResult(schema, stage, "completed",
                        new(existingData["forms"]!.AsArray().Select(item => item!["reference"]!.GetValue<string>()).ToArray(),
                            existingData["grammarProfiles"]!.AsArray().Select(item => item!["reference"]!.GetValue<string>()).ToArray(),
                            [], new([new("conjugation_class", "known", ["strong"], null)], [], [], [])), [], null);
                }
                else if (stage == "pronunciation")
                {
                    var existingData = request["existingData"]!.AsObject();
                    result = new DictionaryAiPronunciationResult(schema, stage, "completed",
                        new(existingData["pronunciations"]!.AsArray().Select(item => item!["reference"]!.GetValue<string>()).ToArray(),
                            [new(null, existingData["lexeme"]!["lemma"]!.GetValue<string>(),
                                "de", "[ˈɡeːən]", null, null, null)]), [], null);
                }
                else if (stage == "lexical_relations")
                    result = new DictionaryAiLexicalRelationsResult(schema, stage, "completed",
                        new(senses.SelectMany(item => new[] { "synonym", "antonym" }.Select(kind =>
                            new DictionaryAiRelationAssessment(item!["reference"]!.GetValue<string>(), kind, "assessed", [], []))).ToArray()), [], null);
                else throw new InvalidOperationException("Unexpected test stage.");
            }
            if (FailStage == stage) return OpenAiDictionaryTestRig.Reply("""{"error":{"code":"server_error"}}""", 500);
            var payload = JsonSerializer.SerializeToNode(result, result.GetType(), Json)!.AsObject();
            if (schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion) payload["failureDetails"] = null;
            if (ProposeCorrection && (schema == DictionaryAiIdentityContract.CoverageSchema || schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion))
            {
                var context = request["existingData"]!["senses"]!.AsArray();
                var firstRef = context[0]!["reference"]!.GetValue<string>();
                payload["data"]!["acceptedSenseRefs"] = new JsonArray(context.Skip(1)
                    .Select(item => (JsonNode?)JsonValue.Create(item!["reference"]!.GetValue<string>())).ToArray());
                payload["correctionProposals"] = JsonSerializer.SerializeToNode(new[]
                { new DictionaryAiCorrectionProposal(firstRef, "meaning_mismatch", "eine andere Bedeutung", "de") }, Json);
            }
            if (MalformedSense && stage == "sense_inventory" && schema != DictionaryAiIdentityContract.CoverageSchema && schema != DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
                payload["unexpected"] = true;
            return OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(payload.ToJsonString(), input: CountedInputTokens).ToJsonString());
        }

        private sealed class Handler(Rig rig) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!.AsObject();
                return rig.Respond(body, request.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal));
            }
        }

        public async ValueTask DisposeAsync()
        {
            transport.Dispose();
            await Gate.DisposeAsync();
        }
    }
}
