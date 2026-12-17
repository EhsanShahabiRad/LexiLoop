using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryLazyContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static DictionaryVerbCoreRequest Core(string query="gehen",string language="de") =>
        new(query,language,"de","en","de-verb-v1","page_1",1,[]);
    internal static DictionaryVerbCoreResult CoreResult() => new(DictionaryLazyContract.CoreSchema,"query_resolution","completed",
        new("word",[new("candidate_1",null,"gehen","verb","word","simple","headword",null,
            [new("new_sense_1",null,"sich zu Fuss bewegen",null,null,null,[new("to go",null,null,new("go",null,null,[]))])])],"more"),[],null);
    internal static DictionarySenseDetailsRequest Details() => new("gehen","de","de","en","de-verb-v1","unspecified",
        OpenAiDictionaryTestRig.Batch().SenseRequest.ExistingData,[]);
    internal static DictionarySenseDetailsResult DetailsResult() => new(DictionaryLazyContract.DetailsSchema,"lexical_relations","completed",
        new("assessed","Bewegung zu einem Ziel.",[new("translation_1","assessed","Movement or departure.")],
            [new("sense_1","synonym","assessed",[],[new("laufen","de",null,null)]),
             new("sense_1","antonym","assessed",[],[])]),[],null);
    private static async Task<DictionaryAiStageWork> Work(OpenAiDictionaryTestRig rig,object request)
    {
        var e=JsonSerializer.SerializeToElement(request,request.GetType(),Json);
        var scope=new DictionaryAiWorkScope(e.GetProperty("stage").GetString()!,e.GetProperty("schemaVersion").GetString()!,
            "de-verb-v1",e.GetProperty("queryText").GetString()!,e.GetProperty("queryLanguage").GetString()!,"de","en",
            request is DictionaryVerbCoreRequest?null:"lexeme_1");
        return new(scope,(await rig.Authorizer.GetPermitAsync(scope))!,request,request is DictionaryVerbCoreRequest?null:Guid.NewGuid());
    }

    [Fact]
    public async Task ColdCoreUsesOneContentGenerationPlusIndependentQualityAndDoesNotRequestDetails()
    {
        using var rig=new OpenAiDictionaryTestRig();var request=Core();var response=CoreResult();
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(response)).ToJsonString()));
        var work=await Work(rig,request);
        Assert.IsType<DictionaryVerbCoreResult>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(4,rig.Calls.Count);Assert.Equal(2,rig.Calls.Count(c=>!c.IsQuality));
        Assert.Equal(2,rig.Authorizer.QualityRecords.Count);Assert.NotNull(work.CoreQualityApproval);
        Assert.All(rig.Calls,call=>{Assert.DoesNotContain("lexiloopIdentity",call.Body);Assert.DoesNotContain("wordLexemeId",call.Body);});
    }

    [Fact]
    public async Task SelectedSenseUsesOnlyOneSmallGenerationAndAllowsAssessedEmptyAntonyms()
    {
        using var rig=new OpenAiDictionaryTestRig();var request=Details();var response=DetailsResult();
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(response)).ToJsonString()));
        var outcome=Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(await Work(rig,request),default));
        DictionaryAiRuntimeValidation.Validate(await Work(rig,request),outcome.Result);
        Assert.Equal(2,rig.Calls.Count);Assert.DoesNotContain(rig.Calls,c=>c.IsQuality);
        Assert.Empty(((DictionarySenseDetailsResult)outcome.Result).Data!.Relations[1].Additions);
    }

    [Theory]
    [InlineData("wrong_owner")][InlineData("duplicate_ref")][InlineData("too_many_senses")]
    [InlineData("too_many_translations")][InlineData("wrong_pos")][InlineData("eager_form")]
    public void CoreRejectsInvalidOwnershipOrBounds(string scenario)
    {
        var result=CoreResult();var owner=result.Data!.Candidates[0];var sense=owner.Senses[0];
        owner=scenario switch {
            "wrong_owner"=>owner with{ExistingLexemeRef="lexeme_404"},
            "duplicate_ref"=>owner with{Senses=[sense with{Reference=owner.Reference}]},
            "too_many_senses"=>owner with{Senses=Enumerable.Range(1,9).Select(i=>sense with{Reference="new_sense_"+i}).ToArray()},
            "too_many_translations"=>owner with{Senses=[sense with{Translations=Enumerable.Range(1,5).Select(i=>new DictionaryVerbCoreTranslation("go "+i,null,null,null)).ToArray()}]},
            "wrong_pos"=>owner with{PartOfSpeechCode="noun"},
            _=>owner with{MatchedForm=new("geht","finite","indicative","present","third","singular")}
        };
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(Core(),result with{Data=result.Data with{Candidates=[owner]}}));
    }

    [Fact]
    public void SenseDetailsCannotWriteAnotherSenseOrOverwriteExistingNotes()
    {
        var request=Details();var response=DetailsResult();
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(request,response with{
            Data=response.Data! with{Relations=[response.Data.Relations[0] with{SenseRef="sense_2"},response.Data.Relations[1]]}}));
        var sense=request.ExistingData.Senses[0] with{UsageNote="existing"};
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(request with{
            ExistingData=request.ExistingData with{Senses=[sense]}},response));
    }

    [Fact]
    public async Task UncertaintyAndCorrectionsAreReviewOutcomesAndNeverAcceptedAdditions()
    {
        using var rig=new OpenAiDictionaryTestRig();var work=await Work(rig,Details());
        var provenance=new DictionaryCorrectionProvenance("openai","test-model",null,"test-prompt","test-limits");
        var uncertain=DetailsResult() with{Status="uncertain",Data=null,ReasonCode="insufficient_confidence"};
        var outcome=Assert.IsType<DictionaryAiUncertaintyReviewRequired>(DictionaryLazyContract.ReadReview(work,
            OpenAiDictionaryTestRig.Json(uncertain),provenance,Guid.NewGuid()));
        Assert.Contains("sense_1",outcome.FailureDetails.AffectedRefs);
        Assert.True(DictionaryUncertaintyReviewContract.IsUncertainty(DictionaryUncertaintyReviewContract.Payload(work,outcome.FailureDetails)));
        var correction=DetailsResult() with{CorrectionProposals=[new("translation_1","meaning_mismatch","walk","en")]};
        Assert.IsType<DictionaryAiReviewRequired>(DictionaryLazyContract.ReadReview(work,OpenAiDictionaryTestRig.Json(correction),provenance,Guid.NewGuid()));
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiRuntimeValidation.Validate(work,correction));
    }

    [Theory]
    [InlineData("classification",null,null,null,null)]
    [InlineData("active_slot","imperative","present","formal",null)]
    [InlineData("active_slot","indicative","present","third","singular")]
    public void ApprovedGrammarSelectorsAreBounded(string section,string? mood,string? tense,string? person,string? number)
    {DictionaryLazyContract.ValidateSelector(new(section,mood,tense,person,number));}

    [Fact]
    public async Task ExistingSenseWithOnlyANewMatchedFormStillRequiresIndependentQuality()
    {
        using var rig=new OpenAiDictionaryTestRig();var old=OpenAiDictionaryTestRig.Batch().SenseRequest.ExistingData;
        var request=Core("geht") with{ExistingData=[new("lexeme_1","gehen","simple",old.Senses)]};
        var candidate=CoreResult().Data!.Candidates[0] with{ExistingLexemeRef="lexeme_1",MatchType="inflected_form",
            MatchedForm=new("geht","finite","indicative","present","third","singular"),
            Senses=[new("result_sense_1","sense_1",old.Senses[0].DefinitionText!,null,null,null,[new("go",null,null,null)])]};
        var result=CoreResult() with{Data=new("word",[candidate],"exhausted")};
        var work=await Work(rig,request);var quality=DictionaryAiCoreQualityContract.Create(work,result);
        Assert.Equal("form",Assert.Single(quality.Candidates).Kind);
        DictionaryLazyContract.ValidateResult(request,result);
    }

    [Fact]
    public async Task KnownGrammarFieldChangesBecomeReviewObservations()
    {
        using var rig=new OpenAiDictionaryTestRig();
        var profile=new DictionaryAiGrammarProfile([new("conjugation_class","known",["strong"],null)],[],[],[]);
        var owner=OpenAiDictionaryTestRig.Batch().GrammarRequest.ExistingData.Lexeme with{Senses=[]};
        var request=new DictionaryVerbGrammarSectionRequest("gehen","de","de","en","de-verb-v1","simple",
            new("classification"),new(owner,[],[new("profile_1","verb",profile)]));
        var candidate=new DictionaryVerbGrammarSectionResult(DictionaryLazyContract.GrammarSchema,"grammar_morphology","completed",
            new([],[],[],profile),[],null);
        var work=await Work(rig,request);
        var outcome=DictionaryLazyContract.ReadReview(work,OpenAiDictionaryTestRig.Json(candidate),
            new("openai","test-model",null,"test-prompt","test-limits"),Guid.NewGuid());
        var observation=Assert.IsType<DictionaryAiUncertaintyReviewRequired>(outcome);
        Assert.Equal("profile_1",Assert.Single(observation.FailureDetails.AffectedRefs));
    }

    [Fact]
    public void ExplicitLemmaPronunciationHasTheCurrentBoundedJobDeadline()
    {
        var now=DateTime.UtcNow;
        var job=new LexiLoop.Domain.Models.Dictionary.DictionaryQueryJob(Guid.NewGuid(),
            LexiLoop.Domain.Models.Dictionary.DictionaryQueryJobPurpose.Optional,
            LexiLoop.Domain.Models.Dictionary.DictionaryAiStage.Pronunciation,DictionaryAiPronunciationContract.SchemaVersion,
            null,null,Guid.NewGuid(),now);
        job.Acquire(Guid.NewGuid(),"{}",now,now.AddSeconds(4800),now.AddSeconds(2400));
        Assert.Equal(now.AddSeconds(180),job.DeadlineAtUtc);
    }

    [Fact]
    public void HistoricalDiscoveryProtocolStillRejectsEmbeddedCoreData()
    {
        var request=new DictionaryAiQueryResolutionRequest("gehen","de","de","en","de-verb-v1",[]);
        Assert.Throws<DictionaryAiContractException>(()=>new DictionaryAiQueryResolutionContract(new(256,256,16,32768),["de","en"],["verb"]).ReadResponse(request,OpenAiDictionaryTestRig.Json(CoreResult())));
    }
}
