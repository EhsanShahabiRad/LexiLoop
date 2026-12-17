using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

[Collection("Dictionary query dispatch")]
public sealed class DictionaryCompactBundleTemporaryPostgresTests
{
    [OriginalReviewTemporaryFact]
    public async Task NoAcceptedBundleKeepsReviewEvidenceWithoutCanonicalContentOrCompletion()
    {
        await using var h = await Harness.Create(); h.HoldAllCore = true; var start = await h.Start();
        await h.Coordinator.ProcessNextAsync(default); await h.Coordinator.ProcessNextAsync(default);
        var read = await h.Store.ReadAsync(start.OperationId!.Value, null, default);
        Assert.Empty(read.Matches); Assert.Equal("closed", read.Progress!.ExecutionState);
        Assert.Null(read.Progress.CoreCompletedAtUtc); Assert.False(await h.Coordinator.ProcessNextAsync(default));
        await using var db = h.F.Open(); Assert.Empty(await db.WordSenses.ToArrayAsync()); Assert.Empty(await db.SenseTranslations.ToArrayAsync());
        var evidence = JsonNode.Parse((await db.DictionaryQueryJobs.SingleAsync(j => j.SchemaVersion == DictionaryLazyContract.CoreV3Schema)).ContextJson!)!["qualityGate"]!;
        Assert.Equal("review", evidence["state"]!.GetValue<string>()); Assert.Equal("lexiloop-core-quality-evidence-v3", evidence["schemaVersion"]!.GetValue<string>());
        Assert.Equal(8, h.Calls);
    }

    [OriginalReviewTemporaryFact]
    public async Task MixedCorePersistsOnlyThreeCompleteBundlesAndReturnsPartial200AcrossScopesWithoutRegeneration()
    {
        await using var h = await Harness.Create();
        var start = await h.Start();
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var read = await h.Store.ReadAsync(start.OperationId!.Value, null, default);
        var match = Assert.Single(read.Matches);
        Assert.Equal(3, match.Lexeme.Senses.Count);
        Assert.Equal(5, match.Lexeme.Senses.Sum(s => s.Translations.Count));
        Assert.Equal("partial", read.Progress!.SupportedCoreState);
        Assert.Equal("closed", read.Progress.ExecutionState);
        Assert.Equal("pending_review", read.Progress.SafeReasonCode);
        Assert.Null(read.Progress.CoreCompletedAtUtc);
        Assert.Equal(8, h.Calls);
        await using (var db = h.F.Open())
        {
            Assert.Equal(3, await db.WordSenses.CountAsync()); Assert.Equal(5, await db.SenseTranslations.CountAsync());
            Assert.False(await db.SenseTranslations.AnyAsync(t => t.TranslationText == "work"));
            Assert.All(await db.WordSenses.ToArrayAsync(), s => Assert.NotNull(s.SourceId));
            Assert.All(await db.SenseTranslations.ToArrayAsync(), t => Assert.NotNull(t.SourceId));
            var job = await db.DictionaryQueryJobs.SingleAsync(j => j.SchemaVersion == DictionaryLazyContract.CoreV3Schema);
            Assert.Equal(DictionaryQueryJobState.Completed, job.State);
            var evidence = JsonNode.Parse(job.ContextJson!)!["qualityGate"]!;
            Assert.Equal("lexiloop-core-quality-evidence-v3", evidence["schemaVersion"]!.GetValue<string>());
            Assert.Equal("partial", evidence["state"]!.GetValue<string>());
            Assert.Contains("work", evidence["candidate"]!.ToJsonString());
            Assert.Contains("Synthetic held meaning", evidence["verification"]!.ToJsonString());
            var root = await db.DictionaryQueryOperations.SingleAsync();
            Assert.Null(root.NextDiscoveryReviewAtUtc);
            Assert.Empty(await db.UserMeanings.ToArrayAsync()); Assert.Empty(await db.CollectionItems.ToArrayAsync());
            Assert.All(await db.DictionaryQueryAttempts.ToArrayAsync(), a => Assert.Equal(DictionaryQueryAttemptState.Settled, a.State));
        }
        var restarted = new EfDictionaryAiRuntimeStore(h.F.Options, h.Clock, queryPolicy: new(true, false),
            queryAllocation: h.Allocation, queryGate: h.Gate, queryUser: new FakeCurrentUserService());
        var cached = await restarted.StartAsync(new("machen", "de", "de", "en"), h.Clock.UtcNow, default);
        Assert.Equal("cached", cached.Admission); Assert.Equal("partial", cached.Progress!.SupportedCoreState);
        await using (var lookupDb = h.F.Open())
        {
            var service = new DictionaryResolutionService(new EfDictionaryLookupService(lookupDb, new FakeCurrentUserService()),
                h.Clock, new(256, "de-verb-v1"), operations: restarted);
            var controller = new DictionaryResolutionController(service, NullLogger<DictionaryResolutionController>.Instance);
            var http = await controller.Resolve(new("machen", "de", "de", "en"), default);
            var result = Assert.IsType<DictionaryResolutionResultDto>(Assert.IsType<OkObjectResult>(http.Result).Value);
            Assert.Equal("resolved", result.Status); Assert.Equal(3, Assert.Single(result.Matches).Lexeme.Senses.Count);
            Assert.Equal("partial", result.CorePage!.CoverageStatus); Assert.False(result.CorePage.HasMore);
            Assert.Equal("pending_review", result.CorePage.ReasonCode);
        }
        Assert.False(await h.Coordinator.ProcessNextAsync(default)); Assert.Equal(8, h.Calls);
    }

    [OriginalReviewTemporaryFact]
    public async Task AcceptedSenseDetailsReuseThePartialRootsExpiryAndAccountingEvenForAnInflectedQuery()
    {
        await using var h = await Harness.Create("machst"); var start = await h.Start();
        await h.Coordinator.ProcessNextAsync(default); await h.Coordinator.ProcessNextAsync(default);
        var match = Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value, null, default)).Matches);
        await using var db = h.F.Open(); var before = await db.DictionaryQueryOperations.AsNoTracking().SingleAsync();
        var detail = await h.Store.RequestDetailsAsync(new(match.Lexeme.Id, match.Lexeme.Senses[0].Id, "en", "sense_details"), default);
        Assert.Equal("pending", detail.Status);
        Assert.Equal(start.OperationId, (await db.DictionaryQueryJobs.SingleAsync(j => j.Id == detail.RequestId)).OperationId);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal("ready", (await h.Store.ReadDetailsAsync(detail.RequestId!.Value, default)).Status);
        var after = await db.DictionaryQueryOperations.AsNoTracking().SingleAsync();
        Assert.Equal(before.ExpiresAtUtc, after.ExpiresAtUtc); Assert.Equal(before.AllocationId, after.AllocationId);
        Assert.Equal("pending_review", after.LastFailureCode); Assert.Null(after.CoreCompletedAtUtc);
        Assert.Equal(10, await db.DictionaryQueryAttempts.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task PersistenceFailureRollsBackEveryAcceptedBundleAndKeepsTheOriginalQualityEvidence()
    {
        await using var h = await Harness.Create(); await h.Start(); await h.Coordinator.ProcessNextAsync(default);
        var work = (await h.Store.AcquireQueryJobAsync(default))!;
        var result = await h.Provider.ExecuteLazyAsync(work, default);
        await using (var db = h.F.Open())
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE pg_temp.sense_translations ADD CONSTRAINT test_reject_cause CHECK (translation_text <> 'cause')");
        await Assert.ThrowsAsync<DbUpdateException>(() => h.Store.CommitQueryJobAsync(work, result, default));
        await h.Store.FinishQueryJobAsync(work, "persistence_unavailable", default);
        await using (var db = h.F.Open())
        {
            Assert.Empty(await db.WordSenses.ToArrayAsync()); Assert.Empty(await db.SenseTranslations.ToArrayAsync());
            Assert.Equal(1, await db.DictionarySources.CountAsync()); // Independently committed identity source only.
            var job = await db.DictionaryQueryJobs.SingleAsync(j => j.SchemaVersion == DictionaryLazyContract.CoreV3Schema);
            Assert.Contains("\"partial\"", job.ContextJson!);
            Assert.Null((await db.DictionaryQueryOperations.SingleAsync()).CoreCompletedAtUtc);
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task CanonicalContextChangeAfterVerificationPreventsAnyBundleCommit()
    {
        await using var h = await Harness.Create(); await h.Start(); await h.Coordinator.ProcessNextAsync(default);
        var work = (await h.Store.AcquireQueryJobAsync(default))!;
        var result = await h.Provider.ExecuteLazyAsync(work, default);
        await using (var db = h.F.Open())
        {
            var owner = await db.WordLexemes.Include(o => o.Word).SingleAsync();
            db.Add(owner.AddSense(owner.Word.LanguageId, "eine inzwischen vorhandene Bedeutung")); await db.SaveChangesAsync();
        }
        Assert.Equal("context_changed", (await Assert.ThrowsAsync<DictionaryAiProviderException>(
            () => h.Store.CommitQueryJobAsync(work, result, default))).ReasonCode);
        await h.Store.FinishQueryJobAsync(work, "context_changed", default);
        await using var check = h.F.Open(); Assert.Single(await check.WordSenses.ToArrayAsync());
        Assert.Empty(await check.SenseTranslations.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task MixedEvidenceCannotBeRelabeledAsAPassedPage()
    {
        await using var h = await Harness.Create(); await h.Start(); await h.Coordinator.ProcessNextAsync(default);
        var work = (await h.Store.AcquireQueryJobAsync(default))!; var result = await h.Provider.ExecuteLazyAsync(work, default);
        await using (var db = h.F.Open())
        {
            var job = await db.DictionaryQueryJobs.SingleAsync(j => j.WorkItemId == work.Permit.WorkItemId);
            var context = JsonNode.Parse(job.ContextJson!)!; context["qualityGate"]!["state"] = "passed";
            var altered = context.ToJsonString();
            await db.DictionaryQueryJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(set => set.SetProperty(j => j.ContextJson, altered));
        }
        Assert.Equal("context_changed", (await Assert.ThrowsAsync<DictionaryAiProviderException>(
            () => h.Store.CommitQueryJobAsync(work, result, default))).ReasonCode);
        await h.Store.FinishQueryJobAsync(work, "context_changed", default);
        await using var check = h.F.Open(); Assert.Empty(await check.WordSenses.ToArrayAsync()); Assert.Empty(await check.SenseTranslations.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public Task FutureIProfilePersistsWithoutAtomicPhrasesAndIsReused() => FocusedGrammarPersistsAndIsReused(false);

    [OriginalReviewTemporaryFact]
    public Task SelectedSenseValencyProfilePersistsAndIsReused() => FocusedGrammarPersistsAndIsReused(true);

    private static async Task FocusedGrammarPersistsAndIsReused(bool valency)
    {
        await using var h = await Harness.Create(); var start = await h.Start();
        Assert.True(await h.Coordinator.ProcessNextAsync(default)); Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var match = Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value, null, default)).Matches);
        await using var db = h.F.Open(); var formCount = await db.WordForms.CountAsync();
        var request = new DictionaryDetailsRequest(match.Lexeme.Id, valency ? match.Lexeme.Senses[0].Id : null,
            "en", "grammar_morphology", valency ? new("sense_valency") : new("active_slot", "indicative", "future_i", "first", "singular"));
        var pending = await h.Store.RequestDetailsAsync(request, default); Assert.Equal("pending", pending.Status);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var ready = await h.Store.ReadDetailsAsync(pending.RequestId!.Value, default);
        Assert.Equal("ready", ready.Status); Assert.NotNull(ready.GrammarSection);
        if (valency) Assert.Equal("transitive", Assert.Single(ready.GrammarSection.SenseValency).Transitivity);
        else Assert.Equal("werde machen", Assert.Single(Assert.Single(ready.GrammarSection.ActiveParadigms).Forms));
        Assert.Equal(formCount, await db.WordForms.CountAsync()); Assert.Single(await db.WordGrammarProfiles.ToArrayAsync());
        Assert.Equal(10, h.Calls); Assert.Equal("ready", (await h.Store.RequestDetailsAsync(request, default)).Status);
        Assert.False(await h.Coordinator.ProcessNextAsync(default)); Assert.Equal(10, h.Calls);
        Assert.Empty(await db.UserMeanings.ToArrayAsync()); Assert.Empty(await db.CollectionItems.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task HeldDefinitionsDoNotBlockAcceptedCoreOrUnrelatedGrammar()
    {
        await using var h=await Harness.Create();h.AcceptAllCore=true;h.HoldDefinitions=true;
        var start=await h.Start();await h.Coordinator.ProcessNextAsync(default);await h.Coordinator.ProcessNextAsync(default);
        var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);var match=Assert.Single(read.Matches);
        Assert.Equal(4,match.Lexeme.Senses.Count);Assert.All(match.Lexeme.Senses,s=>
        {Assert.All(s.Translations,t=>{Assert.Null(t.ReferenceDefinition);Assert.Equal("needs_review",t.ReferenceDefinitionStatus);});});
        await using(var db=h.F.Open())
        {
            Assert.Empty(await db.WordSenseDefinitions.ToArrayAsync());Assert.Equal(6,await db.SenseTranslations.CountAsync());
            Assert.Equal(4,await db.DictionaryComponentStates.CountAsync(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions&&s.ReviewStatus==DictionaryComponentReviewStatus.NeedsReview));
            Assert.Empty(await db.UserMeanings.ToArrayAsync());
        }
        var before=h.Calls;var cached=await h.Store.StartAsync(new("machen","de","de","en"),h.Clock.UtcNow,default);
        Assert.Equal("cached",cached.Admission);Assert.Equal(before,h.Calls);
        var grammar=await h.Store.RequestDetailsAsync(new(match.Lexeme.Id,match.Lexeme.Senses[0].Id,"en","grammar_morphology",new("sense_valency")),default);
        Assert.Equal("pending",grammar.Status);Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal("ready",(await h.Store.ReadDetailsAsync(grammar.RequestId!.Value,default)).Status);
    }

    private static async Task<(Guid Owner,Guid Sense,Guid Sibling)> SeedDefinitionScope(Harness h)
    {
        await using var db=h.F.Open();var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");
        var word=new Word("sein",de.Id);var owner=word.AddLexeme((await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb")).Id);
        var sense=owner.AddSense(de.Id,"existieren; vorhanden sein");sense.AddTranslation(en.Id,"be");sense.AddTranslation(en.Id,"exist");
        var sibling=owner.AddSense(de.Id,"sich an einem Ort befinden");sibling.AddTranslation(en.Id,"be");
        db.Words.Add(word);await db.SaveChangesAsync();return(owner.Id,sense.Id,sibling.Id);
    }

    [OriginalReviewTemporaryFact]
    public async Task CurrentOwnedDetailsUncertaintyIsCapturedOnceWithoutLexicalOrProviderWrites()
    {
        await using var h=await Harness.Create();var ids=await SeedDefinitionScope(h);
        async Task<string> LexicalRows()
        {
            var rows=JsonNode.Parse(await h.F.Canonical())!.AsObject();
            Assert.True(rows.Remove("states"));
            return rows.ToJsonString();
        }
        var before=await LexicalRows();
        var pending=await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);
        Assert.Equal("pending",pending.Status);
        var work=Assert.IsType<DictionaryAiStageWork>(await h.Store.AcquireQueryJobAsync(default));
        Assert.IsType<DictionarySenseDetailsV3Request>(work.Request);
        var candidate=new DictionarySenseDetailsV3Result(DictionaryLazyContract.DetailsV3Schema,"lexical_relations",
            "uncertain",null,[],"insufficient_confidence",[]);
        var review=Assert.IsType<DictionaryAiUncertaintyReviewRequired>(DictionaryLazyContract.ReadTranslationReview(work,
            OpenAiDictionaryTestRig.Json(candidate),DictionaryCorrectionContractTests.Provenance,Guid.NewGuid()));
        var failure=await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>
            DictionaryCorrectionExecution.UnwrapAsync(work,review,h.Store,default));
        Assert.Equal("correction_required",failure.ReasonCode);
        Assert.Equal("stale_context",(await h.Store.CaptureUncertaintyAsync(work,review,default)).Status);
        await h.Store.FinishQueryJobAsync(work,"pending_review",default);
        Assert.Equal("needs_review",(await h.Store.ReadDetailsAsync(pending.RequestId!.Value,default)).Status);
        await using var db=h.F.Open();
        Assert.Equal(DictionaryCorrectionStatus.Pending,Assert.Single(await db.DictionaryCorrectionProposals.ToArrayAsync()).Status);
        Assert.Single(await db.DictionaryCorrectionProposalRevisions.ToArrayAsync());
        Assert.Equal(before,await LexicalRows());
        var states=await db.DictionaryComponentStates.ToArrayAsync();
        Assert.NotEmpty(states); // The pending proposal owns the hold; no successful component assessment is fabricated.
        Assert.All(states,s=>{Assert.Equal(DictionaryComponentReviewStatus.Unreviewed,s.ReviewStatus);
            Assert.Equal(DictionaryComponentCoverageStatus.Missing,s.CoverageStatus);
            Assert.Null(s.ReviewedRevision);Assert.Null(s.NextReviewAtUtc);});
        Assert.Equal(0,h.Calls);
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task ExplicitDefinitionLoadsOnlySelectedSenseAndIsThenCached()
    {
        await using var h=await Harness.Create();h.FocusDefinitionText="to exist or be present";var ids=await SeedDefinitionScope(h);
        var request=new DictionaryDetailsRequest(ids.Owner,ids.Sense,"en","sense_details");
        var pending=await h.Store.RequestDetailsAsync(request,default);Assert.Equal("pending",pending.Status);Assert.Equal(0,h.Calls);
        Assert.All(Assert.Single(pending.Match!.Lexeme.Senses).Translations,t=>Assert.Equal("pending",t.ReferenceDefinitionStatus));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));var read=await h.Store.ReadDetailsAsync(pending.RequestId!.Value,default);
        Assert.Equal("ready",read.Status);Assert.All(Assert.Single(read.Match!.Lexeme.Senses).Translations,t=>Assert.Equal("to exist or be present",t.ReferenceDefinition!.Text));
        Assert.Equal(4,h.Calls);Assert.Equal("ready",(await h.Store.RequestDetailsAsync(request,default)).Status);Assert.Equal(4,h.Calls);
        await using var db=h.F.Open();var definitions=await db.SenseTranslations.Where(t=>t.ReferenceDefinitionText!=null).ToArrayAsync();
        Assert.Equal(2,definitions.Length);Assert.All(definitions,t=>{Assert.Equal(ids.Sense,t.SenseId);Assert.NotNull(t.ReferenceDefinitionSourceId);});
        Assert.Equal("existieren; vorhanden sein",(await db.WordSenses.FindAsync(ids.Sense))!.DefinitionText);
        Assert.Equal(3,await db.SenseTranslations.CountAsync());Assert.Empty(await db.UserMeanings.ToArrayAsync());Assert.Empty(await db.CollectionItems.ToArrayAsync());
        var all=await new EfDictionaryLookupService(db,new FakeCurrentUserService()).FindAsync(new("sein","de","de","en","de-verb-v1",h.Clock.UtcNow));
        Assert.All(Assert.Single(all).Lexeme.Senses.Single(s=>s.Id==ids.Sibling).Translations,t=>{Assert.Null(t.ReferenceDefinition);Assert.Equal("missing",t.ReferenceDefinitionStatus);});
    }

    [OriginalReviewTemporaryFact]
    public async Task UncertainFocusRetainsPrivateEvidenceWithoutVerifierOrCanonicalDefinition()
    {
        await using var h=await Harness.Create();h.UncertainFocus=true;var ids=await SeedDefinitionScope(h);
        var pending=await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));var read=await h.Store.ReadDetailsAsync(pending.RequestId!.Value,default);
        Assert.Equal("needs_review",read.Status);var sense=Assert.Single(read.Match!.Lexeme.Senses);
        Assert.All(sense.Translations,t=>{Assert.Null(t.ReferenceDefinition);Assert.Equal("needs_review",t.ReferenceDefinitionStatus);});Assert.Equal(2,h.Calls);
        await using var db=h.F.Open();Assert.Empty(await db.WordSenseDefinitions.ToArrayAsync());Assert.Equal(3,await db.SenseTranslations.CountAsync());
        var job=await db.DictionaryQueryJobs.SingleAsync();Assert.Contains("insufficient_confidence",job.ContextJson!);
        Assert.Contains("referenceDefinitionEvidence",job.ContextJson!);Assert.DoesNotContain("qualityGate",job.ContextJson!);
    }

    [OriginalReviewTemporaryFact]
    public async Task WrongActualLanguageHeldByVerifierDoesNotReplaceOrLeakCanonicalDefinition()
    {
        await using var h=await Harness.Create();h.HoldDefinitions=true;h.FocusDefinitionText="existieren; vorhanden sein";
        var ids=await SeedDefinitionScope(h);var pending=await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));var read=await h.Store.ReadDetailsAsync(pending.RequestId!.Value,default);
        Assert.Equal("needs_review",read.Status);Assert.All(Assert.Single(read.Match!.Lexeme.Senses).Translations,t=>Assert.Null(t.ReferenceDefinition));Assert.Equal(4,h.Calls);
        await using var db=h.F.Open();Assert.Empty(await db.WordSenseDefinitions.ToArrayAsync());
        var evidence=(await db.DictionaryQueryJobs.SingleAsync()).ContextJson!;Assert.Contains("wrong_language",evidence);
        Assert.Contains("lexiloop-ai-core-quality-v3",evidence);Assert.Equal(3,await db.SenseTranslations.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task DefinitionInsertFailureRollsBackContentStateAndSourceButRetainsProof()
    {
        await using var h=await Harness.Create();var ids=await SeedDefinitionScope(h);
        await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);
        var work=(await h.Store.AcquireQueryJobAsync(default))!;var outcome=Assert.IsType<DictionaryAiAcceptedStage>(await h.Provider.ExecuteLazyAsync(work,default));
        await using(var db=h.F.Open())await db.Database.ExecuteSqlRawAsync("ALTER TABLE pg_temp.sense_translations ADD CONSTRAINT test_reject_definition CHECK (reference_definition_text IS NULL)");
        await Assert.ThrowsAsync<DbUpdateException>(()=>h.Store.CommitQueryJobAsync(work,outcome.Result,default));
        await h.Store.FinishQueryJobAsync(work,"persistence_unavailable",default);
        await using(var db=h.F.Open())
        {
            Assert.Empty(await db.WordSenseDefinitions.ToArrayAsync());Assert.Empty(await db.DictionarySources.ToArrayAsync());
            Assert.Equal(3,await db.SenseTranslations.CountAsync());
            Assert.Contains("translationDefinitions",(await db.DictionaryQueryJobs.SingleAsync()).ContextJson!);
            Assert.All(await db.DictionaryComponentStates.Where(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions).ToArrayAsync(),
                s=>Assert.Equal(DictionaryComponentCoverageStatus.Missing,s.CoverageStatus));
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task CanonicalSourceChangeAfterFocusedProofRejectsTheWholeCommit()
    {
        await using var h=await Harness.Create();var ids=await SeedDefinitionScope(h);
        await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);
        var work=(await h.Store.AcquireQueryJobAsync(default))!;var outcome=Assert.IsType<DictionaryAiAcceptedStage>(await h.Provider.ExecuteLazyAsync(work,default));
        await using(var db=h.F.Open())await db.WordSenses.Where(s=>s.Id==ids.Sense).ExecuteUpdateAsync(set=>
            set.SetProperty(s=>s.DefinitionText,"eine separat geänderte Bedeutung").SetProperty(s=>s.NormalizedDefinitionText,"eine separat geänderte Bedeutung"));
        Assert.Equal("context_changed",(await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>h.Store.CommitQueryJobAsync(work,outcome.Result,default))).ReasonCode);
        await h.Store.FinishQueryJobAsync(work,"context_changed",default);
        await using var check=h.F.Open();Assert.Empty(await check.WordSenseDefinitions.ToArrayAsync());Assert.Equal(3,await check.SenseTranslations.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task FocusedNotesPreserveAcceptedTranslationDefinitionsAndProvenance()
    {
        await using var h=await Harness.Create();var ids=await SeedDefinitionScope(h);h.UncertainFocus=true;Guid sourceId;
        await using(var db=h.F.Open())
        {
            var source=new DictionarySource("synthetic-approved-definition",DictionarySourceKind.Manual);sourceId=source.Id;db.DictionarySources.Add(source);
            var owner=await db.WordLexemes.Include(o=>o.Senses).ThenInclude(s=>s.Translations).SingleAsync(o=>o.Id==ids.Owner);var sense=owner.Senses.Single(s=>s.Id==ids.Sense);
            foreach(var t in sense.Translations){db.Entry(t).Property(t=>t.ReferenceDefinitionText).CurrentValue="to exist or be present";db.Entry(t).Property(t=>t.ReferenceDefinitionSourceId).CurrentValue=source.Id;}
            owner.AddComponentState(DictionaryComponentType.SenseDefinitions,DictionaryComponentCoverageStatus.Complete,DictionaryComponentReviewStatus.AiReviewed,DictionaryLazyContract.TranslationDefinitionProfile,sense,(await db.Languages.SingleAsync(l=>l.Code=="en")).Id,reviewedRevision:1);
            await db.SaveChangesAsync();
        }
        var pending=await h.Store.RequestDetailsAsync(new(ids.Owner,ids.Sense,"en","sense_details"),default);Assert.Equal("pending",pending.Status);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));var read=await h.Store.ReadDetailsAsync(pending.RequestId!.Value,default);
        var result=Assert.Single(read.Match!.Lexeme.Senses);Assert.All(result.Translations,t=>{Assert.Equal("to exist or be present",t.ReferenceDefinition!.Text);Assert.Equal("ready",t.ReferenceDefinitionStatus);});
        Assert.Equal(2,h.Calls);await using var check=h.F.Open();Assert.Equal(2,await check.SenseTranslations.CountAsync(t=>t.ReferenceDefinitionText=="to exist or be present"&&t.ReferenceDefinitionSourceId==sourceId));
    }

    [OriginalReviewTemporaryFact]
    public async Task ConfiguredModelsReachDurableAttemptsCostsContextsAndCanonicalSources()
    {
        var models = new OpenAiDictionaryModels("gpt-6.2-sol", "gpt-6-luna");
        await using var h = await Harness.Create(models: models);
        h.AcceptAllCore = true;
        await h.Start();
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using var db = h.F.Open();
        var jobs = await db.DictionaryQueryJobs.ToDictionaryAsync(item => item.Id);
        var attempts = await db.DictionaryQueryAttempts.ToArrayAsync();
        Assert.Equal(8, attempts.Length);
        foreach (var attempt in attempts)
        {
            var sol = jobs[attempt.JobId].SchemaVersion == DictionaryLazyContract.ResolutionSchema
                && attempt.AttemptNumber == 1;
            Assert.Equal(sol ? "gpt-6.2-sol" : "gpt-6-luna", attempt.ModelCode);
            Assert.Equal(DictionaryQueryAttemptState.Settled, attempt.State);
            if (attempt.RequestKind == DictionaryQueryRequestKind.Generation)
            {
                var cost = attempt.ActualInputTokens!.Value * (sol ? 2m : 0.1m) / 1000000m
                    + attempt.ActualOutputTokens!.Value * (sol ? 10m : 0.5m) / 1000000m;
                var expected = Math.Ceiling(cost * 100000000m) / 100000000m;
                Assert.Equal(expected, attempt.ActualUsd);
            }
        }
        var root = await db.DictionaryQueryOperations.SingleAsync();
        var context = JsonNode.Parse(root.ContextJson)!;
        Assert.Equal("gpt-6.2-sol", context["query"]!["mappingModel"]!["model"]!.GetValue<string>());
        Assert.Equal("gpt-6-luna", context["query"]!["contentModel"]!["model"]!.GetValue<string>());
        var source = await db.DictionarySources.SingleAsync(item => item.Version!.Contains(DictionaryLazyContract.CoreV3Schema));
        Assert.Equal("gpt-6-luna", JsonNode.Parse(source.Attribution!)!["model"]!.GetValue<string>());
        Assert.NotEmpty(await db.SenseTranslations.ToArrayAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task CustomModelWithDifferentRolePricesSettlesAgainstEachRecordedProfile()
    {
        var values = OpenAiDictionaryModelConfigurationTests.CustomSettings();
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(values).Build();
        var models = OpenAiDictionaryModels.FromConfiguration(configuration, _ => null);
        await using var h = await Harness.Create(models: models);
        h.AcceptAllCore = true;
        await h.Start();
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using var db = h.F.Open();
        var jobs = await db.DictionaryQueryJobs.ToDictionaryAsync(item => item.Id);
        var attempts = await db.DictionaryQueryAttempts.ToArrayAsync();
        Assert.Equal(8, attempts.Length);
        foreach (var attempt in attempts)
        {
            Assert.Equal("synthetic-open-model", attempt.ModelCode);
            Assert.Equal(DictionaryQueryAttemptState.Settled, attempt.State);
            if (attempt.RequestKind != DictionaryQueryRequestKind.Generation) continue;
            var mapping = jobs[attempt.JobId].SchemaVersion == DictionaryLazyContract.ResolutionSchema
                && attempt.AttemptNumber == 1;
            var cost = attempt.ActualInputTokens!.Value * (mapping ? 3m : 9m) / 1000000m
                + attempt.ActualOutputTokens!.Value * (mapping ? 7m : 11m) / 1000000m;
            Assert.Equal(Math.Ceiling(cost * 100000000m) / 100000000m, attempt.ActualUsd);
            Assert.Equal(mapping ? 5000 : 6000, attempt.ReservedOutputTokens);
        }
        var source = await db.DictionarySources.SingleAsync(item => item.Version!.Contains(DictionaryLazyContract.CoreV3Schema));
        Assert.Equal(0.000009m, JsonNode.Parse(source.Attribution!)!["modelProfile"]!["inputUsdPerToken"]!.GetValue<decimal>());
        Assert.NotEmpty(await db.SenseTranslations.ToArrayAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    private sealed class Harness : IAsyncDisposable
    {
        internal DictionaryCorrectionReviewTemporaryPostgresTests.Fixture F = null!;
        internal readonly Clock Clock = new(); internal readonly DevelopmentDictionaryAi Allocation = new();
        internal DictionaryQueryDispatchGate Gate = null!; internal EfDictionaryAiRuntimeStore Store = null!;
        internal OpenAiDictionaryProvider Provider = null!; internal DictionaryAiCoordinator Coordinator = null!;
        internal int Calls; internal bool HoldAllCore; internal bool AcceptAllCore, HoldDefinitions, UncertainFocus; internal string? FocusDefinitionText; private string query = "machen";
        private OpenAiDictionaryTransport transport = null!; private LexiLoopDbContext lookupDb = null!;

        internal static async Task<Harness> Create(string query = "machen", OpenAiDictionaryModels? models = null)
        {
            var h = new Harness { query = query };
            try
            {
                h.F = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
                h.Gate = new(h.Clock);
                // This gate is a TEST DOUBLE: fake HTTP and connection-local TEMP tables never dispatch live calls.
                // Do not acquire or interfere with the real API's global session lock while it is running.
                using var configured = new LexiLoopDbContextFactory().CreateDbContext([]);
                var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(configured.Database.GetConnectionString()) { Pooling = false }.ConnectionString);
                await connection.OpenAsync();
                typeof(DictionaryQueryDispatchGate).GetField("connection", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(h.Gate, connection);
                typeof(DictionaryQueryDispatchGate).GetField("readyAt", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(h.Gate, h.Clock.GetUtcNow());
                var limiter = new OpenAiDictionaryCallLimiter(h.Clock);
                h.Store = new(h.F.Options, h.Clock, queryPolicy: new(true, false), queryAllocation: h.Allocation,
                    queryGate: h.Gate, queryLimiter: limiter, queryUser: new FakeCurrentUserService(), dictionaryModels: models);
                h.transport = new(new HttpClient(new Handler(h.Respond)), () => "synthetic-test-credential");
                h.Provider = new(h.transport, limiter, [h.Store], true, h.Clock, enforceCostLimits: false, models: models);
                h.lookupDb = h.F.Open(); var lookup = new EfDictionaryLookupService(h.lookupDb, new FakeCurrentUserService());
                var p = h.Provider; h.Coordinator = new(h.Store, lookup, p, p, p, p, p, p, h.Clock, new(false));
                return h;
            }
            catch { await h.DisposeAsync(); throw; }
        }

        internal Task<DictionaryQueryStartResult> Start() => Store.StartAsync(new(query, "de", "de", "en"), Clock.UtcNow, default);
        private HttpResponseMessage Respond(string body)
        {
            Calls++; var envelope = JsonNode.Parse(body)!;
            if (envelope["max_output_tokens"] is null) return OpenAiDictionaryTestRig.Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            var request = JsonNode.Parse(envelope["input"]!.GetValue<string>())!; var schema = request["schemaVersion"]!.GetValue<string>();
            object result;
            if (schema is DictionaryAiCoreQualityContract.SchemaVersion or DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema)
            {
                var q = request.Deserialize<DictionaryAiCoreQualityRequest>(OpenAiDictionaryTestRig.JsonOptions)!;
                result = new DictionaryAiCoreQualityResult(q.SchemaVersion, q.Stage, "completed", new(q.Candidates.Select(c =>
                {
                    var held = !AcceptAllCore && (c.Reference == "sense_work" || c.Text == "work")
                        || HoldAllCore && q.ParentSchemaVersion == DictionaryLazyContract.CoreV3Schema
                        || HoldDefinitions && c.Kind == "translation_definition";
                    return new DictionaryAiCoreQualityAssessment(c.Reference, held ? "review" : "pass",
                        held ? [c.Kind == "translation_definition" ? "wrong_language" : "unsupported_meaning"] : [], held ? "Synthetic held meaning" : null);
                }).ToArray()), [], null);
            }
            else if (schema == DictionaryLazyContract.ResolutionSchema)
                result = new DictionaryVerbResolutionResult(schema, "query_resolution", "completed", new("word",
                    [new("owner", "machen", "verb", "word", "simple", query == "machen" ? "headword" : "inflected_form",
                        query == "machen" ? null : new(query, "finite", "indicative", "present", "second", "singular"))]), [], null);
            else if (schema == DictionaryLazyContract.CoreV3Schema)
            {
                var core = DictionaryCompactBundleQualityTests.Candidate(request["existingData"]![0]!["reference"]!.GetValue<string>());
                var reference = DictionaryReferenceDefinitionTests.Core(core);
                var data = reference.Data! with { Candidates = reference.Data!.Candidates.Select(o => o with
                { MatchType = "headword", MatchedForm = null, Senses = o.Senses.Select(s => s with
                    { ReferenceDefinition = new("uncertain", "en", null, "missing_context") }).ToArray() }).ToArray() };
                result = new DictionaryVerbCoreV3Result(schema, reference.Stage, reference.Status, data, [], null,
                    data.Candidates.SelectMany(o => o.Senses.SelectMany(s => s.Translations.Select(t =>
                        new DictionaryTranslationDefinitionAssessment(s.Reference, t.TranslationText, null,
                            new("assessed", "en", "To express the selected action using " + t.TranslationText + ".", null))))).ToArray());
            }
            else if (schema == DictionaryLazyContract.DetailsV3Schema)
            {
                var q = request.Deserialize<DictionarySenseDetailsV3Request>(OpenAiDictionaryTestRig.JsonOptions)!;
                var details = DictionaryReferenceDefinitionTests.Details(q, new("uncertain", "en", null, "missing_context"));
                result = new DictionarySenseDetailsV3Result(schema, details.Stage, details.Status, details.Data, [], null,
                    q.RequestedTranslationDefinitions.Select(t => new DictionaryTranslationDefinitionAssessment(
                        t.SenseRef, t.TranslationText, t.TranslationRef, UncertainFocus
                            ? new("uncertain", "en", null, "insufficient_confidence")
                            : new("assessed", "en", FocusDefinitionText ?? "To express this selected use as " + t.TranslationText + ".", null))).ToArray());
            }
            else if (schema == DictionaryLazyContract.GrammarSchema)
            {
                var q = request.Deserialize<DictionaryVerbGrammarSectionRequest>(OpenAiDictionaryTestRig.JsonOptions)!;
                var profile = q.Selector.Section == "sense_valency"
                    ? new DictionaryAiGrammarProfile([], [], [], [new(q.ExistingData.Lexeme.Senses.Single().Reference,
                        "known", "transitive", ["haben"], [new("object", "required", "accusative", null, null)], null)])
                    : new DictionaryAiGrammarProfile([], [], [new(q.Selector.Mood!, q.Selector.Tense!, q.Selector.Person!,
                        q.Selector.Number, "known", ["werde machen"], null)], []);
                result = new DictionaryVerbGrammarSectionResult(schema, "grammar_morphology", "completed", new([], [], [], profile), [], null);
            }
            else throw new InvalidOperationException("Unexpected eager provider request.");
            return OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(result, result.GetType(), OpenAiDictionaryTestRig.JsonOptions), model: envelope["model"]!.GetValue<string>()).ToJsonString());
        }
        public async ValueTask DisposeAsync()
        { transport?.Dispose(); if (lookupDb is not null) await lookupDb.DisposeAsync(); if (Gate is not null) await Gate.DisposeAsync(); if (F is not null) await F.DisposeAsync(); }
    }
    private sealed class Handler(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => respond(await request.Content!.ReadAsStringAsync(token));
    }
    private sealed class Clock : TimeProvider, IDateTimeProvider
    { public DateTime UtcNow => DateTime.UtcNow; public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow; }
}
