using System.Reflection;
using System.Text.Json;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Fixture = LexiLoop.Infrastructure.Tests.DictionaryCorrectionReviewTemporaryPostgresTests.Fixture;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryUncertaintyReviewTemporaryPostgresTests
{
    [OriginalReviewTemporaryFact]
    public async Task ActualAcquisitionCapturesDiagnosisAndSuppressesRepeatedProviderAdmissionUntilConfirmed()
    {
        await using var rig = await Rig.CreateAsync();
        var original = await rig.Database.Canonical();
        var (proposal, observation, work, review) = await rig.CaptureAsync();
        Assert.Equal(original, await rig.Database.Canonical());
        var replay = await rig.Store.CaptureUncertaintyAsync(work, review, default);
        Assert.Contains(replay.Status, new[] { "stored", "duplicate" });
        await using (var db = rig.Database.Open())
        {
            Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync());
            Assert.Single(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
            Assert.Equal(DictionaryQueryExecutionState.Closed,
                (await db.DictionaryQueryOperations.SingleAsync(root => root.AllocationId == rig.Allocation.AllocationId)).ExecutionState);
        }
        var suppressed = await rig.Store.StartAsync(Rig.Request, DateTime.UtcNow, default);
        Assert.Equal("pending_review", suppressed.ReasonCode);
        Assert.Single(suppressed.Matches);
        Assert.Null(suppressed.OperationId);
        var before = await rig.ContextAsync();
        var edit = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 1, DictionaryCorrectionReviewAction.Edited,
            observation, Patch: DictionaryCorrectionReviewPatch.Confirmation, Reason: "Reviewed the captured sense ownership.");
        var drafted = await rig.Database.Service.ExecuteAsync(edit);
        Assert.Equal(drafted, await rig.Database.Service.ExecuteAsync(edit));
        Assert.Equal(original, await rig.Database.Canonical());
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 2,
            DictionaryCorrectionReviewAction.Approved, DraftId: drafted.DraftId)));
        var approve = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 2, DictionaryCorrectionReviewAction.Approved,
            DraftId: drafted.DraftId, Reason: "Approve this unchanged-data confirmation.");
        await rig.Database.Service.ExecuteAsync(approve);
        Assert.Equal("pending_review", (await rig.Store.StartAsync(Rig.Request, DateTime.UtcNow, default)).ReasonCode);
        var apply = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 3, DictionaryCorrectionReviewAction.Applied,
            DraftId: drafted.DraftId, Reason: "Resolve the reviewed ambiguity; reassessment is still required.");
        var receipt = await rig.Database.Service.ExecuteAsync(apply);
        Assert.Equal(receipt, await rig.Database.Service.ExecuteAsync(apply));
        Assert.Equal(original, await rig.Database.Canonical());
        using var audit = JsonDocument.Parse(receipt.AppliedAudit!);
        Assert.True(audit.RootElement.GetProperty("confirmation").GetBoolean());
        Assert.True(audit.RootElement.GetProperty("reassessmentRequired").GetBoolean());
        Assert.Equal(JsonValueKind.Null, audit.RootElement.GetProperty("sourceId").ValueKind);
        Assert.NotEqual(before, await rig.ContextAsync());
        var again = await rig.Store.StartAsync(Rig.Request, DateTime.UtcNow, default);
        Assert.Equal("admitted", again.Admission);
        Assert.NotNull(again.OperationId);
        Assert.Null(again.Progress!.CoreCompletedAtUtc);
        await rig.Store.CancelAsync(again.OperationId.Value, default);
        await using var verify = rig.Database.Open();
        Assert.Empty(await verify.DictionarySources.ToArrayAsync());
        Assert.All(await verify.DictionaryComponentStates.ToArrayAsync(), state =>
        {
            Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, state.ReviewStatus);
            Assert.Null(state.LastReviewedAtUtc);
            Assert.Null(state.NextReviewAtUtc);
        });
        Assert.Empty(await verify.Users.ToArrayAsync());
        Assert.Empty(await verify.UserMeanings.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task AnUncertaintyCaseCanBeEditedApprovedAndAppliedWithoutCertifyingCompleteness()
    {
        await using var rig = await Rig.CreateAsync();
        var (proposal, observation, _, _) = await rig.CaptureAsync();
        var patch = DictionaryCorrectionReviewTests.Patch("sense",
            new ReviewSense("etwas herstellen", "de", null, null, null), rig.SenseId);
        var draft = await rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 1,
            DictionaryCorrectionReviewAction.Edited, observation, Patch: patch));
        await rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 2,
            DictionaryCorrectionReviewAction.Approved, DraftId: draft.DraftId));
        await rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 3,
            DictionaryCorrectionReviewAction.Applied, DraftId: draft.DraftId));
        await using var db = rig.Database.Open();
        Assert.Equal("etwas herstellen", (await db.WordSenses.SingleAsync()).DefinitionText);
        var inventory = await db.DictionaryComponentStates.SingleAsync(state => state.ComponentType == DictionaryComponentType.SenseInventory);
        Assert.Equal(2, inventory.ContentRevision);
        Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, inventory.ReviewStatus);
        Assert.Equal(DictionaryComponentCoverageStatus.Partial, inventory.CoverageStatus);
        Assert.Null(inventory.NextReviewAtUtc);
    }

    [OriginalReviewTemporaryFact]
    public async Task DenialAndChangedCanonicalContextCannotFabricateConfirmationOrCompleteness()
    {
        await using (var rig = await Rig.CreateAsync())
        {
            var (proposal, _, _, _) = await rig.CaptureAsync();
            var before = await rig.Database.Canonical();
            await rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 1,
                DictionaryCorrectionReviewAction.Denied, Reason: "The proposed review is not accepted."));
            Assert.Equal(before, await rig.Database.Canonical());
            await using var verify = rig.Database.Open();
            Assert.Equal(DictionaryCorrectionStatus.Denied, (await verify.DictionaryCorrectionProposals.SingleAsync()).Status);
        }
        await using (var rig = await Rig.CreateAsync())
        {
            var (proposal, observation, _, _) = await rig.CaptureAsync();
            await using (var change = rig.Database.Open())
                await change.WordSenses.Where(sense => sense.Id == rig.SenseId)
                    .ExecuteUpdateAsync(set => set.SetProperty(sense => sense.DefinitionText, "an importer changed the context"));
            var changed = await rig.Database.Canonical();
            await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(),
                proposal, 1, DictionaryCorrectionReviewAction.Edited, observation,
                Patch: DictionaryCorrectionReviewPatch.Confirmation, Reason: "Review stale context.")));
            Assert.Equal(changed, await rig.Database.Canonical());
            await using var verify = rig.Database.Open();
            Assert.Equal(DictionaryCorrectionStatus.Stale, (await verify.DictionaryCorrectionProposals.SingleAsync()).Status);
            Assert.Empty(await verify.DictionaryCorrectionReviewRevisions.ToArrayAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task OrdinaryCorrectionsCannotUseEmptyConfirmationDrafts()
    {
        await using var database = await Fixture.CreateAsync();
        var (proposal, observation, _, _) = await database.Capture("sense");
        var before = await database.Canonical();
        await Assert.ThrowsAsync<ArgumentException>(() => database.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 1,
            DictionaryCorrectionReviewAction.Edited, observation,
            Patch: DictionaryCorrectionReviewPatch.Confirmation, Reason: "Do not bypass a real correction.")));
        Assert.Equal(before, await database.Canonical());
        await using var verify = database.Open();
        Assert.Empty(await verify.DictionaryCorrectionReviewRevisions.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task AConfirmationCannotDismissACorrectionRetainedInTheSameCase()
    {
        await using var rig = await Rig.CreateAsync();
        var (proposalId, observation, _, _) = await rig.CaptureAsync();
        await using (var db = rig.Database.Open())
        {
            var proposal = await db.DictionaryCorrectionProposals.Include(p => p.Revisions).SingleAsync();
            var ordinary = proposal.AddObservation(Guid.NewGuid(), Guid.NewGuid(),
                """{"schemaVersion":"lexiloop-correction-suggestion-v1","suggestions":[],"evidence":[]}""",
                "fixture", "fixture-model", null, "prompt-v1", DictionaryCoreCoverageDiagnosticsContract.SchemaVersion,
                "de-verb-v1", "limits-v1", DateTime.UtcNow);
            db.Entry(ordinary).Property(revision => revision.OriginWorkItemId).CurrentValue = null;
            await db.SaveChangesAsync();
        }
        var before = await rig.Database.Canonical();
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Database.Service.ExecuteAsync(new(Guid.NewGuid(), proposalId,
            1, DictionaryCorrectionReviewAction.Edited, observation,
            Patch: DictionaryCorrectionReviewPatch.Confirmation, Reason: "A correction still needs its own executable draft.")));
        Assert.Equal(before, await rig.Database.Canonical());
        await using var verify = rig.Database.Open();
        Assert.Equal(DictionaryCorrectionStatus.Pending, (await verify.DictionaryCorrectionProposals.SingleAsync()).Status);
        Assert.Empty(await verify.DictionaryCorrectionReviewRevisions.ToArrayAsync());
    }

    private sealed class Rig : IAsyncDisposable
    {
        internal static readonly DictionaryResolutionRequest Request = new("machen", "de", "de", "en");
        internal Fixture Database = null!;
        internal EfDictionaryAiRuntimeStore Store = null!;
        internal Allocation Allocation = new();
        internal Guid SenseId;
        private DictionaryQueryDispatchGate gate = null!;

        internal static async Task<Rig> CreateAsync()
        {
            var result = new Rig { Database = await Fixture.CreateAsync() };
            try
            {
                await using var db = result.Database.Open();
                var de = await db.Languages.Where(language => language.Code == "de").Select(language => language.Id).SingleAsync();
                var en = await db.Languages.Where(language => language.Code == "en").Select(language => language.Id).SingleAsync();
                var pos = await db.PartsOfSpeech.Where(part => part.Code == "verb").Select(part => part.Id).SingleAsync();
                var word = new Word("machen", de);
                var owner = word.AddLexeme(pos, featuresJson: """{"lexiloopIdentity":{"profileVersion":"de-verb-lexical-identity-v1","variantCode":"simple"}}""");
                var sense = owner.AddSense(de, "etwas tun");
                sense.AddTranslation(en, "come on, let's go");
                result.SenseId = sense.Id;
                owner.AddComponentState(DictionaryComponentType.SenseInventory, DictionaryComponentCoverageStatus.Partial,
                    DictionaryComponentReviewStatus.Unreviewed, "de-verb-v1");
                owner.AddComponentState(DictionaryComponentType.Translations, DictionaryComponentCoverageStatus.Partial,
                    DictionaryComponentReviewStatus.Unreviewed, "de-verb-v1", sense, en);
                db.Words.Add(word);
                await db.SaveChangesAsync();
                var time = new QuietClock();
                result.gate = new(time);
                var limiter = new OpenAiDictionaryCallLimiter();
                result.Store = new(result.Database.Options, new SystemDateTimeProvider(), queryPolicy: new(true),
                    queryAllocation: result.Allocation, queryGate: result.gate, queryLimiter: limiter, queryUser: new User());
                await using (var configured = new LexiLoopDbContextFactory().CreateDbContext([]))
                {
                    var gateSettings = new NpgsqlConnectionStringBuilder(configured.Database.GetConnectionString()) { Pooling = false };
                    await using var gateDb = new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>()
                        .UseNpgsql(gateSettings.ConnectionString).Options);
                    await result.gate.InitializeAsync(gateDb, result.Allocation, limiter, default);
                }
                time.Now += TimeSpan.FromSeconds(61);
                Assert.True(result.gate.Ready);
                var context = await result.ContextAsync();
                var now = DateTime.UtcNow.AddSeconds(-1);
                var prior = new DictionaryQueryOperation("machen", de, de, en, Guid.NewGuid(), context, now, now);
                prior.AcceptPage(1, true, 1, now);
                var member = prior.PublishMember(now);
                prior.MarkCoreReady(now);
                prior.Close(now);
                db.DictionaryQueryOperations.Add(prior);
                db.DictionaryQueryResults.Add(new(prior.Id, owner.Id, member.Ordinal, member.Revision, now));
                await db.SaveChangesAsync();
                return result;
            }
            catch { await result.DisposeAsync(); throw; }
        }

        internal async Task<string> ContextAsync()
        {
            await using var db = Database.Open();
            return await (Task<string>)typeof(EfDictionaryAiRuntimeStore)
                .GetMethod("QueryContextAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(Store, [db, Request, CancellationToken.None])!;
        }

        internal async Task<(Guid Proposal, Guid Observation, DictionaryAiStageWork Work,
            DictionaryAiUncertaintyReviewRequired Review)> CaptureAsync()
        {
            var start = await Store.StartAsync(Request, DateTime.UtcNow, default);
            Assert.Equal("admitted", start.Admission);
            Assert.Equal("not_requested", start.Progress!.DiscoveryState);
            var work = Assert.IsType<DictionaryAiStageWork>(await Store.AcquireQueryJobAsync(default));
            var request = Assert.IsType<DictionaryAiIdentityStageRequest>(work.Request);
            var core = Assert.IsType<DictionaryCoreCoverageRequest>(request.LegacyRequest);
            var details = new DictionaryCoverageFailureDetails("sense_ambiguity",
                [core.ExistingData.LexemeRef, core.ExistingData.Senses[0].Reference],
                ["sense_definition", "translation_context"], "The imperative gloss does not establish this sense's ownership.");
            var review = Assert.IsType<DictionaryAiUncertaintyReviewRequired>(new DictionaryCorrectionContract().Classify(work,
                new DictionaryCoreCoverageDiagnosticResult(request.SchemaVersion, request.Stage, "uncertain", null,
                    [], "insufficient_confidence", details), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));
            var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
                DictionaryCorrectionExecution.UnwrapAsync(work, review, Store, default));
            Assert.Equal("correction_required", failure.ReasonCode);
            await Store.FinishQueryJobAsync(work, "pending_review", default);
            await using var db = Database.Open();
            var proposal = await db.DictionaryCorrectionProposals.SingleAsync();
            var observation = await db.DictionaryCorrectionProposalRevisions.SingleAsync();
            Assert.True(DictionaryUncertaintyReviewContract.IsUncertainty(observation.ProposalPayload));
            return (proposal.Id, observation.Id, work, review);
        }

        public async ValueTask DisposeAsync()
        { if (gate is not null) await gate.DisposeAsync(); if (Database is not null) await Database.DisposeAsync(); }
    }

    private sealed class QuietClock : TimeProvider
    { internal DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class User : ICurrentUserService { public Guid UserId { get; } = Guid.NewGuid(); }
    private sealed class Allocation : IDictionaryQueryAllocation
    { public Guid AllocationId { get; } = Guid.NewGuid(); public bool IsActive { get; private set; } = true;
        public bool IsOperator => true; public void Stop() => IsActive = false; }
}
