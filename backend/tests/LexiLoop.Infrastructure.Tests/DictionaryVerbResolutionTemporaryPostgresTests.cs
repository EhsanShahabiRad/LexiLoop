using System.Reflection;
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

[CollectionDefinition("Dictionary query dispatch",DisableParallelization=true)]
public sealed class DictionaryQueryDispatchTestCollection { }

[Collection("Dictionary query dispatch")]
public sealed class DictionaryVerbResolutionTemporaryPostgresTests
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);

    [OriginalReviewTemporaryFact]
    public async Task MissingDefinitionSetPreservesCoreAndExplicitFocusedCompletionCanRetry()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;h.OmitDefinitions=true;
        var start=await h.Start("gehe");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var match=Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value,null,default)).Matches);
        var sense=Assert.Single(match.Lexeme.Senses);Assert.Equal(2,sense.Translations.Count);
        Assert.All(sense.Translations,t=>{Assert.Null(t.ReferenceDefinition);Assert.Equal("missing",t.ReferenceDefinitionStatus);});
        await using(var db=h.F.Open()){
            var state=await db.DictionaryComponentStates.SingleAsync(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions);
            Assert.Equal(DictionaryComponentCoverageStatus.Partial,state.CoverageStatus);
            Assert.Equal(DictionaryComponentReviewStatus.Unreviewed,state.ReviewStatus);
            Assert.Null(state.ReviewedRevision);Assert.Null(state.NextReviewAtUtc);
            Assert.Null(state.LastReviewedAtUtc);Assert.Null(state.LastReviewSourceId);
            var evidence=JsonNode.Parse((await db.DictionaryQueryJobs.SingleAsync(j=>j.SchemaVersion==DictionaryLazyContract.CoreV3Schema)).ContextJson!)!;
            Assert.Equal("partial",evidence["qualityGate"]!["state"]!.GetValue<string>());
            Assert.Single(evidence["qualityGate"]!["candidate"]!["translationDefinitions"]!.AsArray());
            Assert.Equal(DictionaryLazyContract.PendingDefinitionSetsPolicy,evidence["definitionSetPolicy"]!.GetValue<string>());
        }
        var command=new DictionaryDetailsRequest(match.Lexeme.Id,sense.Id,"en","sense_details");
        var first=await h.Store.RequestDetailsAsync(command,default);Assert.Equal("pending",first.Status);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal("partial",(await h.Store.ReadDetailsAsync(first.RequestId!.Value,default)).Status);
        h.OmitDefinitions=false;
        var second=await h.Store.RequestDetailsAsync(command,default);Assert.Equal("pending",second.Status);
        Assert.NotEqual(first.RequestId,second.RequestId);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var completed=await h.Store.ReadDetailsAsync(second.RequestId!.Value,default);Assert.Equal("ready",completed.Status);
        var calls=h.Calls.Count;Assert.Equal("ready",(await h.Store.RequestDetailsAsync(command,default)).Status);Assert.Equal(calls,h.Calls.Count);
        await using(var db=h.F.Open()){
            Assert.Equal(2,await db.SenseTranslations.CountAsync(t=>t.ReferenceDefinitionText!=null));
            Assert.Empty(await db.UserMeanings.ToArrayAsync());Assert.Empty(await db.CollectionItems.ToArrayAsync());
            Assert.All(await db.DictionaryQueryAttempts.ToArrayAsync(),a=>Assert.Equal(DictionaryQueryAttemptState.Settled,a.State));
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task MissingSetWithRejectedDefinitionStillRequiresReviewWithoutErasingCore()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;h.OmitDefinitions=true;h.RejectDefinitions=true;
        var start=await h.Start("gehe");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var match=Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value,null,default)).Matches);
        var sense=Assert.Single(match.Lexeme.Senses);Assert.Equal(2,sense.Translations.Count);
        var details=await h.Store.RequestDetailsAsync(new(match.Lexeme.Id,sense.Id,"en","sense_details"),default);
        Assert.Equal("needs_review",details.Status);
        await using var db=h.F.Open();Assert.Empty(await db.SenseTranslations.Where(t=>t.ReferenceDefinitionText!=null).ToArrayAsync());
        Assert.Equal(DictionaryComponentReviewStatus.NeedsReview,(await db.DictionaryComponentStates.SingleAsync(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions)).ReviewStatus);
    }

    [OriginalReviewTemporaryFact]
    public async Task InvalidOperationalReferenceStopsBeforeQualityWithoutPartialCanonicalWrites()
    {
        foreach (var reference in new[] { "verb-1", "verb.1", "v" + new string('a', 64) })
        {
            await using var h=await Harness.Create();h.MinimalMapping=true;h.MappingReference=reference;
            var start=await h.Start("gehe");
            Assert.True(await h.Coordinator.ProcessNextAsync(default));
            var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
            Assert.Equal("closed",read.Progress!.ExecutionState);
            Assert.Equal("invalid_candidate",read.Progress.SafeReasonCode);
            Assert.Empty(read.Matches);Assert.Equal(2,h.Calls.Count);
            await using var db=h.F.Open();
            Assert.Empty(await db.Words.ToArrayAsync());Assert.Empty(await db.WordForms.ToArrayAsync());
            Assert.Empty(await db.DictionaryQueryCandidates.ToArrayAsync());
            Assert.Empty(await db.UserMeanings.ToArrayAsync());
            Assert.All(await db.DictionaryQueryAttempts.ToArrayAsync(),a=>Assert.Equal(DictionaryQueryAttemptState.Settled,a.State));
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task MinimalMappingsCompleteDifferentColdVerbsWithoutConjugationAndCacheTheirForms()
    {
        foreach(var (query,lemma) in new[]{("gehe","gehen"),("kann","können"),("erreichst","erreichen"),("ruft an","anrufen"),("freut sich","freuen")}){
            await using var h=await Harness.Create(lemma);h.MinimalMapping=true;
            var start=await h.Start(query);Assert.Equal("admitted",start.Admission);
            Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.True(await h.Coordinator.ProcessNextAsync(default));
            Assert.False(await h.Coordinator.ProcessNextAsync(default));
            var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
            Assert.Equal(lemma,Assert.Single(read.Matches).Word.Text);Assert.Equal("ready",read.Progress!.SupportedCoreState);
            Assert.Equal(lemma,Assert.Single(h.CoreRequests).QueryText);Assert.Equal(8,h.Calls.Count);
            Assert.Equal("cached",(await h.Start(query)).Admission);Assert.Equal(8,h.Calls.Count);
            await using var db=h.F.Open();var form=Assert.Single(await db.WordForms.ToArrayAsync());
            Assert.Equal("inflected",form.FormType);Assert.Equal(query,form.FormText);
            Assert.Null(form.Mood);Assert.Null(form.Tense);Assert.Null(form.GrammaticalPerson);Assert.Null(form.GrammaticalNumber);
            Assert.Empty(await db.WordGrammarProfiles.ToArrayAsync());Assert.Empty(await db.UserMeanings.ToArrayAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task KnownHeadwordWithMissingCoreSkipsIdentityGeneration()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;await h.Seed(core:false);
        var start=await h.Start("gehen");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.False(await h.Coordinator.ProcessNextAsync(default));
        Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value,null,default)).Matches);
        Assert.DoesNotContain(DictionaryLazyContract.ResolutionSchema,h.Calls);Assert.Equal(4,h.Calls.Count);
    }

    [OriginalReviewTemporaryFact]
    public async Task PartialIdentityEvidenceDoesNotBlockThePassingOwnersCoreOrClaimFullCoverage()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;h.RejectExtraOwner=true;
        var start=await h.Start("gehe");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
        Assert.Single(read.Matches);Assert.Equal("partial",read.Progress!.SupportedCoreState);
        Assert.Equal("pending_review",read.Progress.SafeReasonCode);Assert.Null(read.Progress.CoreCompletedAtUtc);
        await using var db=h.F.Open();Assert.Single(await db.Words.ToArrayAsync());
        Assert.False(await db.Words.AnyAsync(w=>w.Text=="stehen"));Assert.Empty(await db.DictionaryCorrectionProposals.ToArrayAsync());
        var evidence=(await db.DictionaryQueryJobs.SingleAsync(j=>j.SchemaVersion==DictionaryLazyContract.ResolutionSchema)).ContextJson!;
        Assert.Contains("owner_rejected",evidence);Assert.Equal("partial",JsonNode.Parse(evidence)!["qualityGate"]!["state"]!.GetValue<string>());
    }

    [OriginalReviewTemporaryFact]
    public async Task DistinctMappedOwnersReceiveSeparateLemmaCoreScopesAndPreserveBothResults()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;h.MultipleOwners=true;
        var start=await h.Start("synthetic_surface");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var partial=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
        Assert.Single(partial.Matches);Assert.Equal(1,partial.Progress!.PendingCandidateCount);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var read=await h.Store.ReadAsync(start.OperationId.Value,null,default);
        Assert.Equal(new[]{"gehen","stehen"},read.Matches.Select(m=>m.Word.Text).Order().ToArray());
        Assert.Equal("ready",read.Progress!.SupportedCoreState);Assert.Equal(12,h.Calls.Count);
        Assert.Equal(new[]{"gehen","stehen"},h.CoreRequests.Select(r=>r.QueryText).ToArray());
        Assert.All(h.CoreRequests,r=>Assert.Equal(r.QueryText,Assert.Single(r.ExistingData).Lemma));
    }

    [OriginalReviewTemporaryFact]
    public async Task FailedCoreRetainsTheMappingAndLaterRetryGeneratesOnlyCore()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;h.UncertainCore=true;
        var first=await h.Start("gehe");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){Assert.Single(await db.WordForms.ToArrayAsync());Assert.Empty(await db.WordSenses.ToArrayAsync());}
        h.UncertainCore=false;h.Clock.Now=h.Clock.Now.AddMinutes(16);
        var second=await h.Start("gehe");Assert.NotEqual(first.OperationId,second.OperationId);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        Assert.Single((await h.Store.ReadAsync(second.OperationId!.Value,null,default)).Matches);
        Assert.Equal(2,h.Calls.Count(s=>s==DictionaryLazyContract.ResolutionSchema));Assert.Equal(10,h.Calls.Count);
    }

    [OriginalReviewTemporaryFact]
    public async Task KnownAliasesShareTheSameInFlightOwnerCore()
    {
        await using var h=await Harness.Create();h.MinimalMapping=true;var id=await h.Seed(core:false);
        await using(var db=h.F.Open()){
            var owner=await db.WordLexemes.SingleAsync(o=>o.Id==id);
            db.AddRange(owner.AddForm("inflected","gehe",sourceId:owner.SourceId),owner.AddForm("inflected","geht",sourceId:owner.SourceId));await db.SaveChangesAsync();
        }
        var first=await h.Start("gehe");var second=await h.Start("geht");
        Assert.Equal("reused",second.Admission);Assert.Equal(first.OperationId,second.OperationId);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal("cached",(await h.Start("geht")).Admission);Assert.Equal(4,h.Calls.Count);
        await using(var db=h.F.Open()){Assert.Single(await db.DictionaryQueryOperations.ToArrayAsync());Assert.Single(await db.DictionaryQueryJobs.ToArrayAsync());}
    }

    [OriginalReviewTemporaryFact]
    public async Task MissingFormReusesFourExistingSensesAndSixTranslationsAcrossUsersWithoutSemanticGeneration()
    {
        await using var h=await Harness.Create();var owner=await h.Seed(core:true);
        var start=await h.Start("geht");Assert.Equal("admitted",start.Admission);
        Assert.Equal(start.OperationId,(await h.Start("geht")).OperationId);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
        var match=Assert.Single(read.Matches);Assert.Equal(owner,match.Lexeme.Id);
        Assert.Equal(4,match.Lexeme.Senses.Count);Assert.Equal(6,match.Lexeme.Senses.Sum(s=>s.Translations.Count));
        Assert.Equal("closed",read.Progress!.ExecutionState);Assert.Equal("ready",read.Progress.SupportedCoreState);
        Assert.Equal(4,h.Calls.Count);Assert.DoesNotContain(DictionaryLazyContract.CoreV2Schema,h.Calls);
        Assert.False(await h.Coordinator.ProcessNextAsync(default));Assert.Equal("cached",(await h.Start("geht")).Admission);
        await using var db=h.F.Open();Assert.Single(await db.WordForms.ToArrayAsync());
        var other=new EfDictionaryLookupService(db,new OtherUser());
        Assert.Equal(owner,Assert.Single(await other.FindAsync(new("geht","de","de","en","de-verb-v1",h.Clock.UtcNow),default)).Lexeme.Id);
        Assert.Empty(await db.UserMeanings.ToArrayAsync());Assert.Empty(await db.CollectionItems.ToArrayAsync());
        Assert.Equal(4,await db.WordSenses.CountAsync());Assert.Equal(6,await db.SenseTranslations.CountAsync());
        Assert.All(await db.DictionaryQueryAttempts.ToArrayAsync(),a=>Assert.Equal(DictionaryQueryAttemptState.Settled,a.State));
    }

    [OriginalReviewTemporaryFact]
    public async Task CompatibleLegacyOwnerWithoutIdentityMetadataIsReusedWithoutRewritingItsFields()
    {
        await using var h=await Harness.Create();var owner=await h.Seed(core:true,identity:false);
        var start=await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal(owner,Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value,null,default)).Matches).Lexeme.Id);
        await using var db=h.F.Open();Assert.Single(await db.WordLexemes.ToArrayAsync());
        Assert.Null((await db.WordLexemes.SingleAsync()).FeaturesJson);Assert.Equal(4,h.Calls.Count);
    }

    [OriginalReviewTemporaryFact]
    public async Task RejectedConditionalTranslationPreservesIndependentlyVerifiedFormAndTerminatesTheRoot()
    {
        await using var h=await Harness.Create();h.RejectCore=true;
        var start=await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){
            Assert.Single(await db.WordForms.ToArrayAsync());Assert.Empty(await db.WordSenses.ToArrayAsync());
            Assert.Equal(2,await db.DictionaryQueryJobs.CountAsync());
        }
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.False(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){
            Assert.Single(await db.WordForms.ToArrayAsync());Assert.Empty(await db.WordSenses.ToArrayAsync());
            Assert.Empty(await db.SenseTranslations.ToArrayAsync());
            var root=await db.DictionaryQueryOperations.SingleAsync();Assert.Equal(DictionaryQueryExecutionState.Closed,root.ExecutionState);
            Assert.Equal("no_supported_result",root.LastFailureCode);
            Assert.Equal(DictionaryQueryCandidateState.Failed,(await db.DictionaryQueryCandidates.SingleAsync()).State);
            Assert.Empty(await db.UserMeanings.ToArrayAsync());
        }
        Assert.Equal(8,h.Calls.Count);Assert.All(h.CoreRequests,r=>Assert.Single(r.ExistingData));
    }

    [OriginalReviewTemporaryFact]
    public async Task ColdHeadwordUsesOnlyIndependentIdentityAndOneNecessaryOwnerBoundCorePage()
    {
        await using var h=await Harness.Create();var start=await h.Start("gehen");
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.Equal(4,h.Calls.Count);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.Equal(8,h.Calls.Count);
        Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);Assert.Single(read.Matches);
        Assert.Equal("closed",read.Progress!.ExecutionState);Assert.Equal("ready",read.Progress.SupportedCoreState);
        Assert.Equal("cached",(await h.Start("gehen")).Admission);Assert.Equal(8,h.Calls.Count);
        await using var db=h.F.Open();Assert.Equal(2,await db.DictionaryQueryJobs.CountAsync());
        Assert.Empty(await db.WordGrammarProfiles.ToArrayAsync());Assert.Empty(await db.LexicalRelations.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task RejectedIdentityCannotPersistAFormOrQueueCore()
    {
        await using var h=await Harness.Create();h.RejectIdentity=true;
        var start=await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using var db=h.F.Open();Assert.Empty(await db.Words.ToArrayAsync());Assert.Empty(await db.WordForms.ToArrayAsync());
        Assert.Single(await db.DictionaryQueryJobs.ToArrayAsync());Assert.Equal(4,h.Calls.Count);
        Assert.Equal(DictionaryQueryExecutionState.Closed,(await db.DictionaryQueryOperations.SingleAsync()).ExecutionState);
    }

    [OriginalReviewTemporaryFact]
    public async Task DistinctAnalysesOfTheSameSurfaceAreStoredAndReusedWithoutDuplicateOwners()
    {
        await using var h=await Harness.Create();await h.Seed(core:true);h.MultipleAnalyses=true;
        var start=await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using var db=h.F.Open();var forms=await db.WordForms.OrderBy(f=>f.GrammaticalPerson).ToArrayAsync();
        Assert.Equal(2,forms.Length);Assert.Equal(new[]{"second","third"},forms.Select(f=>f.GrammaticalPerson));
        Assert.Single(await db.WordLexemes.ToArrayAsync());Assert.Single(await db.DictionaryQueryCandidates.ToArrayAsync());
        Assert.Equal("cached",(await h.Start("geht")).Admission);Assert.Equal(4,h.Calls.Count);
    }

    [OriginalReviewTemporaryFact]
    public async Task ColdKannCompletesCoreAndKeepsBothAnalysesForTheNextSearch()
    {
        await using var h=await Harness.Create("können");h.MultipleAnalyses=true;
        var start=await h.Start("kann");Assert.Equal("admitted",start.Admission);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.Equal(4,h.Calls.Count);
        await using(var db=h.F.Open()){
            Assert.Empty(await db.WordSenses.ToArrayAsync());Assert.Single(await db.WordLexemes.ToArrayAsync());
            Assert.Equal(new[]{"first","third"},await db.WordForms.OrderBy(f=>f.GrammaticalPerson).Select(f=>f.GrammaticalPerson).ToArrayAsync());
        }
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.Equal(8,h.Calls.Count);
        Assert.False(await h.Coordinator.ProcessNextAsync(default));
        var read=await h.Store.ReadAsync(start.OperationId!.Value,null,default);
        var match=Assert.Single(read.Matches);Assert.Equal("können",match.Word.Text);
        Assert.Equal(2,match.MatchedFormIds.Count);Assert.Equal("can",Assert.Single(Assert.Single(match.Lexeme.Senses).Translations).TranslationText);
        Assert.Equal("closed",read.Progress!.ExecutionState);Assert.Equal("ready",read.Progress.SupportedCoreState);
        Assert.Single(h.CoreRequests);Assert.Equal("cached",(await h.Start("kann")).Admission);Assert.Equal(8,h.Calls.Count);
        await using(var db=h.F.Open()){
            Assert.Single(await db.Words.ToArrayAsync());Assert.Single(await db.DictionaryQueryCandidates.ToArrayAsync());
            Assert.Equal(2,await db.WordForms.CountAsync());Assert.Empty(await db.UserMeanings.ToArrayAsync());
            Assert.All(await db.DictionaryQueryAttempts.ToArrayAsync(),a=>Assert.Equal(DictionaryQueryAttemptState.Settled,a.State));
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task KannAfterKannstReusesTheOwnerCoreWithoutAnotherMeaningGeneration()
    {
        await using var h=await Harness.Create("können");var initial=await h.Start("kannst");
        Assert.True(await h.Coordinator.ProcessNextAsync(default));Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var owner=Assert.Single((await h.Store.ReadAsync(initial.OperationId!.Value,null,default)).Matches).Lexeme.Id;
        Assert.Equal(8,h.Calls.Count);Assert.Single(h.CoreRequests);h.MultipleAnalyses=true;
        var start=await h.Start("kann");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        var match=Assert.Single((await h.Store.ReadAsync(start.OperationId!.Value,null,default)).Matches);
        Assert.Equal(owner,match.Lexeme.Id);Assert.Equal(2,match.MatchedFormIds.Count);
        Assert.Equal(12,h.Calls.Count);Assert.Single(h.CoreRequests);
        Assert.False(await h.Coordinator.ProcessNextAsync(default));Assert.Equal("cached",(await h.Start("kann")).Admission);
        await using var db=h.F.Open();Assert.Single(await db.Words.ToArrayAsync());Assert.Single(await db.WordSenses.ToArrayAsync());
        Assert.Equal(3,await db.WordForms.CountAsync());Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task PrincipalPartsWithEmptyAtomicFormsBecomeSearchableInTheGrammarCommit()
    {
        await using var h=await Harness.Create();await h.Seed(core:true);
        var hit=await h.Start("gehen");var owner=Assert.Single(hit.Matches).Lexeme.Id;
        var details=await h.Store.RequestDetailsAsync(new(owner,null,"en","grammar_morphology",new("principal_parts")),default);
        Assert.Equal("pending",details.Status);Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.Equal("ready",(await h.Store.ReadDetailsAsync(details.RequestId!.Value,default)).Status);
        Assert.Equal("cached",(await h.Start("geht")).Admission);Assert.Equal(2,h.Calls.Count);
        await using var db=h.F.Open();Assert.Equal(4,await db.WordForms.CountAsync());
        Assert.False(await db.WordForms.AnyAsync(f=>f.FormText=="sein"));
        Assert.All(await db.WordForms.ToArrayAsync(),f=>Assert.NotNull(f.SourceId));
        Assert.Single(await db.WordGrammarProfiles.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task ExistingReviewedPrincipalPartsAreReconciledGenericallyOnceWithoutProviderAdmission()
    {
        await using var h=await Harness.Create();var owner=await h.Seed(core:true,grammar:true);
        var hit=await h.Start("geht");Assert.Equal("cached",hit.Admission);Assert.Equal(owner,Assert.Single(hit.Matches).Lexeme.Id);
        await using(var db=h.F.Open()){
            var profile=await db.WordGrammarProfiles.SingleAsync();var forms=await db.WordForms.ToArrayAsync();
            Assert.Equal(4,forms.Length);Assert.All(forms,f=>Assert.Equal(profile.SourceId,f.SourceId));
            Assert.Equal(2,(await db.DictionaryComponentStates.SingleAsync()).ContentRevision);
            Assert.Empty(await db.DictionaryQueryOperations.ToArrayAsync());
        }
        Assert.Equal("cached",(await h.Start("geht")).Admission);Assert.Empty(h.Calls);
        await using(var db=h.F.Open())Assert.Equal(4,await db.WordForms.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task UnattributedOrStalePrincipalPartsDoNotAuthorizeRepair()
    {
        foreach(var mode in new[]{"unattributed","stale","blocked","malformed"}){
            await using var h=await Harness.Create();await h.Seed(core:true,grammar:true,grammarMode:mode);
            var start=await h.Start("geht");Assert.Empty(start.Matches);
            await using var db=h.F.Open();Assert.Empty(await db.WordForms.ToArrayAsync());Assert.Empty(h.Calls);
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task UnverifiedCommitAndChangedLeaseAreRejectedWithoutCanonicalWrites()
    {
        await using var h=await Harness.Create();await h.Start("geht");
        var work=(await h.Store.AcquireQueryJobAsync(default))!;Assert.NotNull(work);
        Assert.Equal("no_supported_result",(await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>
            h.Store.CommitQueryJobAsync(work,DictionaryVerbResolutionContractTests.Result(),default))).ReasonCode);
        var candidate=await h.Provider.ExecuteLazyAsync(work,default);
        await using(var changed=h.F.Open())await changed.DictionaryAiWorkItems.Where(w=>w.Id==work.Permit.WorkItemId)
            .ExecuteUpdateAsync(set=>set.SetProperty(w=>w.LeaseToken,(Guid?)Guid.NewGuid()));
        Assert.Equal("work_not_owned",(await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>
            h.Store.CommitQueryJobAsync(work,candidate,default))).ReasonCode);
        await h.Store.FinishQueryJobAsync(work,"cancelled",default);
        await using var db=h.F.Open();Assert.Empty(await db.Words.ToArrayAsync());Assert.Empty(await db.WordForms.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task ResolvedAliasesRetainEarlierOwnerChargesInsteadOfStartingANewChain()
    {
        await using var h=await Harness.Create();await h.Seed(core:true);
        var first=await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){
            var generation=await db.DictionaryQueryAttempts.FirstAsync(a=>a.RequestKind==DictionaryQueryRequestKind.Generation);
            // Synthetic retained charge near the owner ceiling; all writes are temporary fixture rows.
            await db.DictionaryQueryAttempts.Where(a=>a.Id==generation.Id).ExecuteUpdateAsync(set=>
                set.SetProperty(a=>a.ReservedUsd,0.05m).SetProperty(a=>a.ActualUsd,(decimal?)0.0499999m));
        }
        var second=await h.Start("ging");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){
            Assert.False(await db.WordForms.AnyAsync(f=>f.FormText=="ging"));
            var root=await db.DictionaryQueryOperations.SingleAsync(r=>r.Id==second.OperationId);
            Assert.Equal("chain_budget_limit",root.LastFailureCode);Assert.Equal(DictionaryQueryExecutionState.Closed,root.ExecutionState);
            Assert.True(await db.WordForms.AnyAsync(f=>f.FormText=="geht"));Assert.Equal(6,await db.SenseTranslations.CountAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task ReviewBlockAddedDuringProviderWorkPreventsMappingCommit()
    {
        await using var h=await Harness.Create();var ownerId=await h.Seed(core:true);
        await h.Start("geht");var work=(await h.Store.AcquireQueryJobAsync(default))!;
        var result=await h.Provider.ExecuteLazyAsync(work,default);
        await using(var db=h.F.Open()){
            var owner=await db.WordLexemes.SingleAsync(o=>o.Id==ownerId);
            db.Add(owner.AddComponentState(DictionaryComponentType.SenseInventory,DictionaryComponentCoverageStatus.Partial,
                DictionaryComponentReviewStatus.NeedsReview,"de-verb-v1"));await db.SaveChangesAsync();
        }
        Assert.Equal("pending_review",(await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>h.Store.CommitQueryJobAsync(work,result,default))).ReasonCode);
        await h.Store.FinishQueryJobAsync(work,"pending_review",default);
        await using(var db=h.F.Open()){Assert.Empty(await db.WordForms.ToArrayAsync());Assert.Equal(6,await db.SenseTranslations.CountAsync());}
    }

    [OriginalReviewTemporaryFact]
    public async Task OversizedConditionalCoreContextFailsClosedWithoutHangingOrLosingTheMapping()
    {
        await using var h=await Harness.Create();var ownerId=await h.Seed(core:false);
        await using(var db=h.F.Open()){
            var owner=await db.WordLexemes.Include(o=>o.Word).SingleAsync(o=>o.Id==ownerId);
            db.Add(owner.AddSense(owner.Word.LanguageId,new string('x',257)));await db.SaveChangesAsync();
        }
        await h.Start("geht");Assert.True(await h.Coordinator.ProcessNextAsync(default));
        Assert.False(await h.Coordinator.ProcessNextAsync(default));Assert.Equal(4,h.Calls.Count);
        await using(var db=h.F.Open()){
            Assert.Single(await db.WordForms.ToArrayAsync());var root=await db.DictionaryQueryOperations.SingleAsync();
            Assert.Equal(DictionaryQueryExecutionState.Closed,root.ExecutionState);Assert.Equal("context_limit",root.LastFailureCode);
            Assert.Empty(await db.SenseTranslations.ToArrayAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task ExistingComponentClaimBlocksBothRepairAndNewMappingWithoutChangingCanonicalData()
    {
        await using var h=await Harness.Create();await h.Seed(core:true,grammar:true);
        await using(var db=h.F.Open()){
            var state=await db.DictionaryComponentStates.Include(s=>s.WordLexeme).ThenInclude(o=>o.Word).SingleAsync();
            var en=await db.Languages.Where(l=>l.Code=="en").Select(l=>l.Id).SingleAsync();
            db.Add(DictionaryAiWorkItem.CreateComponentWork("synthetic-existing-claim",DictionaryAiStage.GrammarMorphology,state,
                state.WordLexeme.Word.LanguageId,en,state.ContentRevision,DictionaryAiGrammarContract.SchemaVersion,"de-verb-v1"));
            await db.SaveChangesAsync();
        }
        var start=await h.Start("geht");Assert.Equal("admitted",start.Admission);
        Assert.True(await h.Coordinator.ProcessNextAsync(default));
        await using(var db=h.F.Open()){
            Assert.Empty(await db.WordForms.ToArrayAsync());Assert.Equal(6,await db.SenseTranslations.CountAsync());
            Assert.Equal("work_not_owned",(await db.DictionaryQueryOperations.SingleAsync()).LastFailureCode);
            Assert.Equal(DictionaryAiWorkStatus.Pending,(await db.DictionaryAiWorkItems.SingleAsync(w=>w.OperationKey=="synthetic-existing-claim")).Status);
        }
    }

    private sealed class OtherUser:ICurrentUserService{public Guid UserId{get;}=Guid.NewGuid();}
    private sealed class Clock:TimeProvider,IDateTimeProvider{internal DateTimeOffset Now=DateTimeOffset.UtcNow;public DateTime UtcNow=>Now.UtcDateTime;public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Handler(Func<string,HttpResponseMessage> respond):HttpMessageHandler{
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>respond(await request.Content!.ReadAsStringAsync(token));}

    private sealed class Harness:IAsyncDisposable
    {
        internal DictionaryCorrectionReviewTemporaryPostgresTests.Fixture F=null!;
        internal readonly Clock Clock=new();internal DictionaryQueryDispatchGate Gate=null!;
        internal EfDictionaryAiRuntimeStore Store=null!;internal DictionaryAiCoordinator Coordinator=null!;internal OpenAiDictionaryProvider Provider=null!;
        internal readonly List<string> Calls=[];internal readonly List<DictionaryVerbCoreV2Request> CoreRequests=[];
        internal bool RejectCore,RejectIdentity,MultipleAnalyses;
        internal bool MinimalMapping, RejectExtraOwner, MultipleOwners, UncertainCore;
        internal bool OmitDefinitions,RejectDefinitions;
        internal string MappingReference="owner_1";
        private string lemma="gehen";
        private OpenAiDictionaryTransport transport=null!;private LexiLoopDbContext lookupDb=null!;
        internal static async Task<Harness> Create(string lemma="gehen"){
            var h=new Harness{F=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync(),lemma=lemma};
            try {
            h.Gate=new(h.Clock);var limiter=new OpenAiDictionaryCallLimiter(h.Clock);var budget=new OpenAiDictionaryRunBudget(1m);
            var allocation=new OpenAiDictionaryQueryAllocation(budget,true);
            await using(var db=new LexiLoopDbContextFactory().CreateDbContext([])){
                db.Database.SetConnectionString(new Npgsql.NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()){Pooling=false}.ConnectionString);
                var mockConnection=new Npgsql.NpgsqlConnection(db.Database.GetConnectionString());
                await mockConnection.OpenAsync();
                // Fake HTTP and TEMP tables: do not acquire the running API's global session lock.
                typeof(DictionaryQueryDispatchGate).GetField("connection",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(h.Gate,mockConnection);
                typeof(DictionaryQueryDispatchGate).GetField("readyAt",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(h.Gate,h.Clock.GetUtcNow());
            }
            h.Clock.Now=h.Clock.Now.AddSeconds(61);Assert.True(h.Gate.Ready);
            h.Store=new(h.F.Options,h.Clock,queryPolicy:new(true),queryAllocation:allocation,queryGate:h.Gate,queryLimiter:limiter,queryUser:new FakeCurrentUserService());
            h.transport=new(new HttpClient(new Handler(h.Respond)),()=>"synthetic-local-test-credential");
            var provider=h.Provider=new OpenAiDictionaryProvider(h.transport,limiter,[h.Store],true,h.Clock,budget);
            h.lookupDb=h.F.Open();var lookup=new EfDictionaryLookupService(h.lookupDb,new FakeCurrentUserService());
            h.Coordinator=new(h.Store,lookup,provider,provider,provider,provider,provider,provider,h.Clock,new(false));return h;
            }catch{await h.DisposeAsync();throw;}
        }
        internal Task<DictionaryQueryStartResult> Start(string query)=>Store.StartAsync(new(query,"de","de","en"),Clock.UtcNow,default);
        private HttpResponseMessage Respond(string body){
            var input=JsonNode.Parse(body)!;var request=JsonNode.Parse(input["input"]!.GetValue<string>())!;
            var schema=request["schemaVersion"]!.GetValue<string>();Calls.Add(schema);
            if(input["max_output_tokens"] is null)return OpenAiDictionaryTestRig.Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            object result;
            if(schema is DictionaryAiCoreQualityContract.SchemaVersion or DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema){
                var q=request.Deserialize<DictionaryAiCoreQualityRequest>(Json)!;
                var reject=DictionaryLazyContract.IsCorePage(q.ParentSchemaVersion)?RejectCore:RejectIdentity;
                result=new DictionaryAiCoreQualityResult(q.SchemaVersion,q.Stage,"completed",new(q.Candidates.Select(c=>{
                    var held=reject||RejectDefinitions&&c.Kind=="translation_definition";
                    return new DictionaryAiCoreQualityAssessment(c.Reference,
                        held?"review":c.Reference=="owner_rejected"?"reject":"pass",held?["insufficient_evidence"]:c.Reference=="owner_rejected"?["unsupported_meaning"]:[],held||c.Reference=="owner_rejected"?"Synthetic independent review verdict.":null);
                }).ToArray()),[],null);
            }else if(schema==DictionaryLazyContract.ResolutionSchema){
                var r=DictionaryVerbResolutionContractTests.Result(request["queryText"]!.GetValue<string>());
                if(MinimalMapping){
                    var query=request["queryText"]!.GetValue<string>();
                    var candidate=r.Data!.Candidates[0] with{Reference=MappingReference,Lemma=lemma,MatchType=query==lemma?"headword":"inflected_form",
                        MatchedForm=query==lemma?null:new(query,"inflected",null,null,null,null)};
                    r=r with{Data=new("word",RejectExtraOwner||MultipleOwners
                        ?[candidate,candidate with{Reference=RejectExtraOwner?"owner_rejected":"owner_other",Lemma="stehen"}]:[candidate])};
                }
                if(lemma=="können"&&!MinimalMapping)r=r with{Data=new("word",[r.Data!.Candidates[0] with{Lemma=lemma,
                    MatchedForm=r.Data.Candidates[0].MatchedForm! with{Person=r.Data.Candidates[0].MatchedForm!.FormText=="kannst"?"second":"first"}}])};
                result=MultipleAnalyses?r with{Data=new("word",[r.Data!.Candidates[0],r.Data.Candidates[0] with{Reference="owner_2",MatchedForm=r.Data.Candidates[0].MatchedForm! with{Person=lemma=="können"?"third":"second",Number=lemma=="können"?"singular":"plural"}}])}:r;
                Assert.DoesNotContain("existingData",request.ToJsonString());Assert.DoesNotContain("translationText",request.ToJsonString());
            }else if(schema is DictionaryLazyContract.CoreV2Schema or DictionaryLazyContract.CoreV3Schema){
                var r=request.Deserialize<DictionaryVerbCoreV2Request>(Json)!;CoreRequests.Add(r);var owner=Assert.Single(r.ExistingData);
                var form=r.QueryText=="gehen"?null:new DictionaryAiAtomicForm(r.QueryText,"finite","indicative","present","third","singular");
                var reference=DictionaryReferenceDefinitionTests.Core(new DictionaryVerbCoreResult(DictionaryLazyContract.CoreSchema,"query_resolution","completed",new("word",[
                    DictionaryLazyContractTests.CoreResult().Data!.Candidates[0] with{ExistingLexemeRef=owner.Reference,
                        MatchType=form is null?"headword":"inflected_form",MatchedForm=form}],"exhausted"),[],null));
                if(schema==DictionaryLazyContract.CoreV2Schema)result=reference;
                else if(lemma=="können"||MinimalMapping){
                    var modal=DictionaryCoreAtomicFormTests.Result(r.QueryText,r.QueryText=="kannst"?"second":"first");
                    result=UncertainCore?modal with{Status="uncertain",ReasonCode="insufficient_confidence",Data=null,TranslationDefinitions=[]}
                        :modal with{Data=modal.Data! with{Candidates=[modal.Data!.Candidates[0] with{ExistingLexemeRef=owner.Reference,Lemma=owner.Lemma,
                            MatchType=r.QueryText==owner.Lemma?"headword":"inflected_form",MatchedForm=r.QueryText==owner.Lemma?null:modal.Data.Candidates[0].MatchedForm}]}};
                }else{
                    var data=reference.Data! with{Candidates=reference.Data!.Candidates.Select(c=>c with{Senses=c.Senses.Select(s=>s with{
                        ReferenceDefinition=new("uncertain","en",null,"missing_context")}).ToArray()}).ToArray()};
                    result=new DictionaryVerbCoreV3Result(schema,reference.Stage,reference.Status,data,[],null,
                        data.Candidates.SelectMany(c=>c.Senses.SelectMany(s=>s.Translations.Select(t=>new DictionaryTranslationDefinitionAssessment(
                            s.Reference,t.TranslationText,null,new("assessed","en","To express the selected action using "+t.TranslationText+".",null))))).ToArray());
                }
            }else if(schema==DictionaryLazyContract.DetailsV3Schema){
                var r=request.Deserialize<DictionarySenseDetailsV3Request>(Json)!;
                var old=DictionaryReferenceDefinitionTests.Details(r,new("uncertain","en",null,"missing_context"));
                var sense=r.ExistingData.Senses.Single();
                result=new DictionarySenseDetailsV3Result(schema,old.Stage,old.Status,old.Data,[],null,
                    sense.Translations.Select(t=>new DictionaryTranslationDefinitionAssessment(sense.Reference,t.TranslationText,t.Reference,
                        new("assessed","en","To express this selected sense using "+t.TranslationText+".",null))).ToArray());
            }else if(schema==DictionaryLazyContract.GrammarSchema){
                result=new DictionaryVerbGrammarSectionResult(schema,"grammar_morphology","completed",new([],[],[],Parts()),[],null);
            }else throw new InvalidOperationException("Unexpected provider work: "+schema);
            if(OmitDefinitions&&result is DictionaryVerbCoreV3Result {Data:not null} core){
                var owner=core.Data.Candidates[0];var sense=owner.Senses[0];
                result=core with{Data=core.Data with{Candidates=[owner with{Senses=[sense with{Translations=[sense.Translations[0],new("be able to",null,null,null)]}]}]},
                    TranslationDefinitions=core.TranslationDefinitions.Take(1).ToArray()};
            }else if(OmitDefinitions&&result is DictionarySenseDetailsV3Result details)
                result=details with{TranslationDefinitions=details.TranslationDefinitions.Take(1).ToArray()};
            return OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(result,result.GetType(),Json), model: input["model"]!.GetValue<string>()).ToJsonString());
        }
        private static DictionaryAiGrammarProfile Parts()=>new([],[new("infinitive","known",["gehen"],null),new("present_3sg","known",["geht"],null),
            new("preterite","known",["ging"],null),new("past_participle","known",["gegangen"],null),new("auxiliary","known",["sein"],null)],[],[]);
        internal async Task<Guid> Seed(bool core,bool identity=true,bool grammar=false,string? grammarMode=null){
            await using var db=F.Open();var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");
            var pos=await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb");var source=new DictionarySource("synthetic-existing-source",DictionarySourceKind.Manual);db.Add(source);
            var word=new Word("gehen",de.Id);var owner=word.AddLexeme(pos.Id,featuresJson:identity?JsonSerializer.Serialize(new{lexiloopIdentity=new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile,"simple")},Json):null,sourceId:source.Id);
            if(core)foreach(var i in Enumerable.Range(1,4)){
                var sense=owner.AddSense(de.Id,"bestehende Bedeutung "+i,displayOrder:i,sourceId:source.Id);
                sense.AddTranslation(en.Id,"go "+i,sourceId:source.Id);
                if(i<=2)sense.AddTranslation(en.Id,"walk "+i,displayOrder:1,sourceId:source.Id);
            }
            if(grammar){
                var parts=Parts();var json=JsonSerializer.Serialize(new{schemaVersion=DictionaryAiGrammarContract.SchemaVersion,profile=parts,
                    contributions=new[]{new{sourceId=source.Id,additions=parts}}},Json);
                if(grammarMode=="malformed")json="""{"schemaVersion":"lexiloop-ai-grammar-morphology-v1","profile":{"principalParts":[{"key":"present_3sg","assessmentStatus":"known","values":["geht",null]}]}}""";
                if(grammarMode=="unattributed")json=JsonSerializer.Serialize(new{schemaVersion=DictionaryAiGrammarContract.SchemaVersion,profile=parts},Json);
                owner.AddGrammarProfile("verb",featuresJson:json,sourceId:grammarMode=="unattributed"?null:source.Id);
                owner.AddComponentState(DictionaryComponentType.GrammarMorphology,DictionaryComponentCoverageStatus.Partial,
                    grammarMode=="blocked"?DictionaryComponentReviewStatus.NeedsReview:DictionaryComponentReviewStatus.AiReviewed,"de-verb-v1",
                    contentRevision:1,reviewedRevision:grammarMode=="stale"?null:1,lastReviewSourceId:source.Id,lastReviewedAtUtc:Clock.UtcNow);
            }
            db.Add(word);await db.SaveChangesAsync();return owner.Id;
        }
        public async ValueTask DisposeAsync(){transport?.Dispose();if(lookupDb is not null)await lookupDb.DisposeAsync();if(Gate is not null)await Gate.DisposeAsync();await F.DisposeAsync();}
    }
}
