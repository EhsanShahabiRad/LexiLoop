using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class TranslationDefinitionTests
{
    internal static DictionaryVerbCoreV3Request CoreRequest() => new("machen","de","de","en","de-verb-v1","page_2",2,[new("lexeme_1","machen","simple",[])],[]);
    internal static DictionaryVerbCoreV3Result Core()
    {
        var old=DictionaryReferenceDefinitionTests.Core();
        var data=old.Data! with {Candidates=old.Data!.Candidates.Select(o=>o with {Senses=o.Senses.Select(s=>s with
            {ReferenceDefinition=new("uncertain","en",null,"missing_context")}).ToArray()}).ToArray()};
        var definitions=data.Candidates.SelectMany(o=>o.Senses.SelectMany(s=>s.Translations.Select(t=>
            new DictionaryTranslationDefinitionAssessment(s.Reference,t.TranslationText,null,new("assessed","en",
                "To express the selected action using " + t.TranslationText + ".",null))))).ToArray();
        return new(DictionaryLazyContract.CoreV3Schema,old.Stage,old.Status,data,[],null,definitions);
    }
    internal static DictionarySenseDetailsV3Request Focus() => new("gehen","de","de","en","de-verb-v1","simple",
        new("lexeme_1","gehen","verb","word",[new("sense_1","sich zu Fuß fortbewegen","de",null,null,null,
            [new("translation_1","walk","en",null,null),new("translation_2","go","en",null,null)])]),[],[]);
    internal static DictionarySenseDetailsV3Result Details(DictionarySenseDetailsV3Request input)
    {
        var old=DictionaryReferenceDefinitionTests.Details(input,new("uncertain","en",null,"missing_context"));
        return new(DictionaryLazyContract.DetailsV3Schema,old.Stage,old.Status,old.Data,[],null,
            [new("sense_1","walk","translation_1",new("assessed","en","To travel on foot by taking steps.",null)),
             new("sense_1","go","translation_2",new("assessed","en","To move to a place, on foot in this use.",null))]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApprovedPendingPolicyKeepsOriginalMissingEvidenceAndBindsProofToThatPolicy(bool allMissing)
    {
        using var rig=new OpenAiDictionaryTestRig();
        var input=CoreRequest() with{DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy};
        var candidate=Core();candidate=candidate with{TranslationDefinitions=allMissing?[]:candidate.TranslationDefinitions.Skip(1).ToArray()};
        DictionaryReferenceDefinitionTests.Respond(rig,candidate);var work=await rig.WorkAsync(input);
        var returned=Assert.IsType<DictionaryVerbCoreV3Result>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(DictionaryAiCoreQualityContract.Payload(candidate),DictionaryAiCoreQualityContract.Payload(returned));Assert.False(DictionaryLazyContract.DefinitionSetIsComplete(input,returned));
        var quality=DictionaryAiCoreQualityContract.Create(work,returned);
        var verification=new DictionaryAiCoreQualityResult(quality.SchemaVersion,quality.Stage,"completed",
            new(quality.Candidates.Select(c=>new DictionaryAiCoreQualityAssessment(c.Reference,"pass",[],null)).ToArray()),[],null);
        Assert.Equal("partial",DictionaryAiCoreQualityContract.AcceptanceState(work,returned,verification));
        Assert.Equal(candidate.Data!.Candidates.Sum(c=>c.Senses.Count),DictionaryAiCoreQualityContract.ApprovedReferenceCore(work,returned).Data!.Candidates.Sum(c=>c.Senses.Count));
        Assert.DoesNotContain("definitionSetPolicy",DictionaryAiCoreQualityContract.Payload(input),StringComparison.OrdinalIgnoreCase);
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input with{DefinitionSetPolicy=null},candidate));
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work with{Request=input with{DefinitionSetPolicy=null}},returned));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingFocusedAssessmentsPreserveSuppliedDataWithoutInventingMissingDefinitions(bool allMissing)
    {
        using var rig=new OpenAiDictionaryTestRig();
        var input=Focus() with{DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy};
        var candidate=Details(input);candidate=candidate with{TranslationDefinitions=allMissing?[]:candidate.TranslationDefinitions.Take(1).ToArray()};
        DictionaryReferenceDefinitionTests.Respond(rig,candidate);var work=await rig.WorkAsync(input);
        var accepted=Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(DictionaryAiCoreQualityContract.Payload(candidate),DictionaryAiCoreQualityContract.Payload(accepted.Result));
        Assert.Equal(allMissing?2:4,rig.Calls.Count);
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input with{DefinitionSetPolicy=null},candidate));
        var bad=candidate with{TranslationDefinitions=[Details(input).TranslationDefinitions[0] with{SenseRef="foreign_sense"}]};
        Assert.Equal("translation_definition_binding",Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input,bad)).ValidationRule);
    }

    [Fact]
    public void MissingTranslationDefinitionReportsTheExactCoverageRule()
    {
        var result=Core();
        result=result with{TranslationDefinitions=result.TranslationDefinitions.Skip(1).ToArray()};
        var error=Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(CoreRequest(),result));
        Assert.Equal("translation_definition_count",error.ValidationRule);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("foreign_sense")]
    [InlineData("foreign_translation")]
    public void DefinitionBindingFailuresRemainStrictAndIdentifyTheRule(string scenario)
    {
        var result=Details(Focus());var first=result.TranslationDefinitions[0];
        var second=scenario switch{
            "duplicate"=>first,
            "foreign_sense"=>result.TranslationDefinitions[1] with{SenseRef="foreign_sense"},
            _=>result.TranslationDefinitions[1] with{TranslationText="foreign_translation"}};
        var error=Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(Focus(),result with{TranslationDefinitions=[first,second]}));
        Assert.Equal("translation_definition_binding",error.ValidationRule);
    }

    [Fact]
    public async Task CurrentProducerAuditsEveryTranslationAndVersionsCoreAndFocusedPrompts()
    {
        using var rig=new OpenAiDictionaryTestRig();var input=CoreRequest();var candidate=Core();
        DictionaryReferenceDefinitionTests.Respond(rig,candidate);
        await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(input),default);
        Assert.All(rig.Calls.Where(c=>!c.IsQuality),c=>{
            var prompt=System.Text.Json.Nodes.JsonNode.Parse(c.Body)!["instructions"]!.GetValue<string>();
            Assert.Contains("NOT the sense count",prompt);
            Assert.Contains("uncertain definition, null text",prompt);
        });
        Assert.Equal("lexiloop-openai-compact-verb-core-prompt-v2",rig.Provider.Usage[0].PromptVersion);
        using var focused=new OpenAiDictionaryTestRig();var focus=Focus();
        DictionaryReferenceDefinitionTests.Respond(focused,Details(focus));
        await focused.Provider.ExecuteLazyAsync(await focused.WorkAsync(focus),default);
        Assert.Equal("lexiloop-openai-missing-translation-definition-prompt-v1",focused.Provider.Usage[0].PromptVersion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task FocusRequestsOnlyMissingDefinitionsAndCountsAcceptedContextAsCovered(int cachedCount)
    {
        using var rig=new OpenAiDictionaryTestRig();var input=Focus();var candidate=Details(input);
        input=input with {ExistingTranslationDefinitions=candidate.TranslationDefinitions.Take(cachedCount).Select(d=>
            new DictionaryTranslationDefinitionContext(d.SenseRef,d.TranslationRef!,"en",d.Definition.Text!)).ToArray()};
        candidate=candidate with {TranslationDefinitions=candidate.TranslationDefinitions.Skip(cachedCount).ToArray()};
        var work=await rig.WorkAsync(input);DictionaryReferenceDefinitionTests.Respond(rig,candidate);
        var outcome=Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(DictionaryAiCoreQualityContract.Payload(candidate),DictionaryAiCoreQualityContract.Payload(outcome.Result));
        Assert.True(DictionaryLazyContract.DefinitionSetIsComplete(input,outcome.Result));
        var call=Assert.Single(rig.Calls,c=>!c.IsCount&&!c.IsQuality);
        var body=System.Text.Json.Nodes.JsonNode.Parse(call.Body)!;
        var sent=System.Text.Json.Nodes.JsonNode.Parse(body["input"]!.GetValue<string>())!;
        var targets=sent["requestedTranslationDefinitions"]!.AsArray();
        Assert.Equal(2-cachedCount,targets.Count);
        var schema=body["text"]!["format"]!["schema"]!;
        Assert.Equal(2-cachedCount,schema["properties"]!["translationDefinitions"]!["maxItems"]!.GetValue<int>());
        Assert.Equal(candidate.TranslationDefinitions.Select(d=>d.TranslationRef),targets.Select(t=>t!["translationRef"]!.GetValue<string>()));
        Assert.Contains("Do not echo or rewrite existingTranslationDefinitions",body["instructions"]!.GetValue<string>());
        Assert.Equal(cachedCount==2?2:4,rig.Calls.Count);
        if(cachedCount==2)Assert.Null(work.CoreQualityApproval);
        else
        {
            var proof=DictionaryAiCoreQualityContract.Create(work,candidate);
            Assert.Equal(2-cachedCount,proof.Candidates.Count);
            Assert.All(proof.Candidates,c=>Assert.Equal("translation_definition",c.Kind));
            var stored=Details(input).TranslationDefinitions[0];
            var changed=input with {ExistingTranslationDefinitions=[new(stored.SenseRef,stored.TranslationRef!,"en",stored.Definition.Text+" Changed.")]};
            Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work with{Request=changed},candidate));
        }
    }

    [Fact]
    public void FocusedOmissionsStayPendingAndCachedDefinitionsRemainImmutable()
    {
        var input=Focus();var candidate=Details(input);var stored=candidate.TranslationDefinitions[0];
        input=input with {ExistingTranslationDefinitions=[new(stored.SenseRef,stored.TranslationRef!,"en",stored.Definition.Text!)]};
        var omitted=candidate with{TranslationDefinitions=[]};
        Assert.Equal("translation_definition_count",Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input,omitted)).ValidationRule);
        var pending=input with{DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy};
        DictionaryLazyContract.ValidateResult(pending,omitted);Assert.False(DictionaryLazyContract.DefinitionSetIsComplete(pending,omitted));
        DictionaryLazyContract.ValidateResult(input,candidate);
        var changed=candidate with{TranslationDefinitions=[stored with{Definition=stored.Definition with{Text=stored.Definition.Text+" Changed."}},candidate.TranslationDefinitions[1]]};
        Assert.Equal("translation_definition_immutable",Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input,changed)).ValidationRule);
    }

    [Fact]
    public async Task CoreVerifiesEveryExactTranslationDefinitionWithoutChangingBaseBundles()
    {
        using var rig=new OpenAiDictionaryTestRig();var input=CoreRequest();var candidate=Core();var work=await rig.WorkAsync(input);
        DictionaryReferenceDefinitionTests.Respond(rig,candidate);
        var result=Assert.IsType<DictionaryVerbCoreV3Result>(await rig.Provider.ExecuteLazyAsync(work,default));
        var proof=DictionaryAiCoreQualityContract.Create(work,result);
        Assert.Equal(DictionaryAiCoreQualityContract.TranslationDefinitionSchema,proof.SchemaVersion);
        Assert.Equal(candidate.TranslationDefinitions.Count,proof.Candidates.Count(i=>i.Kind=="translation_definition"));
        Assert.DoesNotContain(proof.Candidates,i=>i.Kind=="reference_definition");
        Assert.Equal(candidate.Data!.Candidates[0].Senses.Count,DictionaryAiCoreQualityContract.ApprovedReferenceCore(work,result).Data!.Candidates[0].Senses.Count);
        Assert.All(result.TranslationDefinitions,d=>Assert.True(DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work,result,d)));
        var changed=result with {TranslationDefinitions=result.TranslationDefinitions.Select((d,i)=>i==0?d with {Definition=d.Definition with {Text="tampered"}}:d).ToArray()};
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work,changed));
        Assert.Equal(4,rig.Calls.Count);
    }

    [Fact]
    public async Task FocusUsesSeparateDefinitionsAndHoldsOnlyTheDefinitionSetWhenOneNeedsReview()
    {
        using var rig=new OpenAiDictionaryTestRig();var input=Focus();var candidate=Details(input);var work=await rig.WorkAsync(input);
        DictionaryReferenceDefinitionTests.Respond(rig,candidate,i=>i.Text.Contains("taking steps")?"review":"pass");
        var outcome=Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.IsType<DictionarySenseDetailsV3Result>(outcome.Result);
        Assert.False(DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work,candidate,candidate.TranslationDefinitions[0]));
        Assert.True(DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work,candidate,candidate.TranslationDefinitions[1]));
        var proof=DictionaryAiCoreQualityContract.Create(work,candidate);Assert.Equal(2,proof.Candidates.Count);
        Assert.All(proof.Candidates,i=>Assert.Equal("sense_1",i.ParentSenseRef));
        Assert.Contains("translation_2",proof.ExistingData.GetRawText());
        Assert.Equal(4,rig.Calls.Count);
    }

    [Fact]
    public void StrictOwnershipLanguageCoverageAndLegacyWireBoundariesAreEnforced()
    {
        var input=Focus();var candidate=Details(input);DictionaryLazyContract.ValidateResult(input,candidate);
        foreach(var changed in new[]{candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0]]},
            candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0],candidate.TranslationDefinitions[0]]},
            candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0] with {SenseRef="foreign_sense"},candidate.TranslationDefinitions[1]]},
            candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0] with {TranslationRef="translation_2"},candidate.TranslationDefinitions[1]]},
            candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0] with {Definition=new("assessed","de","gehen",null)},candidate.TranslationDefinitions[1]]},
            candidate with {TranslationDefinitions=[candidate.TranslationDefinitions[0] with {Definition=new("assessed","en",new string('x',513),null)},candidate.TranslationDefinitions[1]]}})
            Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(input,changed));
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.Read<DictionarySenseDetailsV2Result>(DictionaryAiCoreQualityContract.Payload(candidate)));
        DictionaryLazyContract.ValidateResult(DictionaryReferenceDefinitionTests.Focus(),DictionaryReferenceDefinitionTests.Details(DictionaryReferenceDefinitionTests.Focus()));
        var quality=DictionaryAiCoreQualityContract.Create(DictionaryCorrectionContractTests.Work(input),candidate);
        Assert.Throws<DictionaryAiContractException>(()=>new DictionaryAiCoreQualityContract().ValidateRequest(quality with {SchemaVersion=DictionaryAiCoreQualityContract.ReferenceSchemaVersion}));
        var oldInput=DictionaryReferenceDefinitionTests.Focus();
        var oldQuality=DictionaryAiCoreQualityContract.Create(DictionaryCorrectionContractTests.Work(oldInput),DictionaryReferenceDefinitionTests.Details(oldInput));
        Assert.Throws<DictionaryAiContractException>(()=>new DictionaryAiCoreQualityContract().ValidateRequest(oldQuality with {SchemaVersion=DictionaryAiCoreQualityContract.TranslationDefinitionSchema}));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UncertainOrUnchangedDefinitionsDoNotStartAnIndependentVerifier(bool cached)
    {
        using var rig=new OpenAiDictionaryTestRig();var input=Focus();var result=Details(input);
        if(cached)input=input with {ExistingTranslationDefinitions=result.TranslationDefinitions.Select(d=>
            new DictionaryTranslationDefinitionContext(d.SenseRef,d.TranslationRef!,"en",d.Definition.Text!)).ToArray()};
        else result=result with {TranslationDefinitions=result.TranslationDefinitions.Select(d=>d with {Definition=new("uncertain","en",null,"insufficient_confidence")}).ToArray()};
        var work=await rig.WorkAsync(input);DictionaryReferenceDefinitionTests.Respond(rig,result);
        Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(2,rig.Calls.Count);Assert.Null(work.CoreQualityApproval);
    }

    [Fact]
    public async Task CanonicalProjectionUsesTheExactTranslationAndNeverCopiesTheSharedDefinition()
    {
        await using var db=new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var de=new Language("de","German","Deutsch",1);var en=new Language("en","English","English",2);var pos=new PartOfSpeech("Verb","verb",1);
        var source=new DictionarySource("Synthetic definitions",DictionarySourceKind.Dataset,version:"translation-definition-tests");
        db.AddRange(de,en,pos,source);
        var word=new Word("gehen",de.Id);var owner=word.AddLexeme(pos.Id);var sense=owner.AddSense(de.Id,"sich zu Fuß fortbewegen");
        sense.AddDefinition(en.Id,"This legacy shared explanation must not be copied.");
        var walk=sense.AddTranslation(en.Id,"walk");var go=sense.AddTranslation(en.Id,"go");
        walk.CompleteMissingReferenceDefinition("To travel on foot by taking steps.",source.Id,DateTime.UtcNow);
        go.CompleteMissingReferenceDefinition("To move to a place, on foot in this use.",source.Id,DateTime.UtcNow);
        db.Words.Add(word);db.DictionaryComponentStates.Add(owner.AddComponentState(DictionaryComponentType.SenseDefinitions,DictionaryComponentCoverageStatus.Complete,
            DictionaryComponentReviewStatus.AiReviewed,DictionaryLazyContract.TranslationDefinitionProfile,sense,en.Id,reviewedRevision:1));
        await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var result=Assert.Single(await new EfDictionaryLookupService(db,new FakeCurrentUserService()).FindAsync(new("gehen","de","de","en","de-verb-v1",DateTime.UtcNow)));
        var translations=result.Lexeme.Senses.Single().Translations;
        Assert.Equal("To travel on foot by taking steps.",translations.Single(t=>t.TranslationText=="walk").ReferenceDefinition!.Text);
        Assert.Equal("To move to a place, on foot in this use.",translations.Single(t=>t.TranslationText=="go").ReferenceDefinition!.Text);
        Assert.All(translations,t=>Assert.Equal("ready",t.ReferenceDefinitionStatus));Assert.Empty(await db.UserMeanings.ToArrayAsync());
        var state=await db.DictionaryComponentStates.SingleAsync();state.InvalidateAfterReviewedChange(false,DateTime.UtcNow);await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var stale=Assert.Single(await new EfDictionaryLookupService(db,new FakeCurrentUserService()).FindAsync(new("gehen","de","de","en","de-verb-v1",DateTime.UtcNow)));
        Assert.All(stale.Lexeme.Senses.Single().Translations,t=>{Assert.Null(t.ReferenceDefinition);Assert.Equal("needs_review",t.ReferenceDefinitionStatus);});
        Assert.Equal(2,await db.SenseTranslations.CountAsync(t=>t.ReferenceDefinitionText!=null));
    }

    [Fact]
    public void DomainAndEfPreserveIndependentProvenanceAndRejectImplicitReplacement()
    {
        var sense=new Word("gehen",Guid.NewGuid()).AddLexeme(Guid.NewGuid()).AddSense(Guid.NewGuid(),"Bewegung");
        var translation=sense.AddTranslation(Guid.NewGuid(),"walk");var source=Guid.NewGuid();var now=DateTime.UtcNow;
        translation.CompleteMissingReferenceDefinition(" To walk on foot. ",source,now);
        Assert.Equal("To walk on foot.",translation.ReferenceDefinitionText);Assert.Equal(source,translation.ReferenceDefinitionSourceId);
        translation.CompleteMissingReferenceDefinition("To walk on foot.",Guid.NewGuid(),now);Assert.Equal(source,translation.ReferenceDefinitionSourceId);
        Assert.Throws<InvalidOperationException>(()=>translation.CompleteMissingReferenceDefinition("Another meaning.",source,now));
        Assert.Throws<ArgumentException>(()=>translation.CompleteMissingReferenceDefinition(new string('x',513),source,now));
        Assert.Throws<ArgumentException>(()=>translation.CompleteMissingReferenceDefinition("bad\ntext",source,now));
        using var db=new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var entity=db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SenseTranslation))!;
        Assert.Contains(entity.GetCheckConstraints(),c=>c.Name=="CK_sense_translations_reference_definition");
        Assert.Equal(DeleteBehavior.Restrict,Assert.Single(entity.GetForeignKeys(),f=>f.Properties.Any(p=>p.Name==nameof(SenseTranslation.ReferenceDefinitionSourceId))).DeleteBehavior);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
