using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryVerbResolutionContractTests
{
    internal static DictionaryVerbResolutionRequest Request(string query="geht") => new(query,"de","de","en","de-verb-v1");
    internal static DictionaryVerbResolutionResult Result(string query="geht") => new(DictionaryLazyContract.ResolutionSchema,
        "query_resolution","completed",new("word",[new("owner_1","gehen","verb","word","simple",
            query=="gehen"?"headword":"inflected_form",query=="gehen"?null:new(query,"finite","indicative","present","third","singular"))]),[],null);

    private static async Task<DictionaryAiStageWork> Work(OpenAiDictionaryTestRig rig,DictionaryVerbResolutionRequest request) =>
        new(new("query_resolution",request.SchemaVersion,"de-verb-v1",request.QueryText,"de","de","en",null),
            (await rig.Authorizer.GetPermitAsync(new("query_resolution",request.SchemaVersion,"de-verb-v1",request.QueryText,"de","de","en",null)))!,request,null);

    [Theory]
    [InlineData("geht")][InlineData("gehen")]
    public async Task MinimalMappingAndHeadwordRequireIndependentIdentityProof(string query)
    {
        using var rig=new OpenAiDictionaryTestRig();var request=Request(query);var result=Result(query);
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        var work=await Work(rig,request);
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work,result));
        Assert.IsType<DictionaryVerbResolutionResult>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(4,rig.Calls.Count);Assert.NotNull(work.CoreQualityApproval);
        var quality=DictionaryAiCoreQualityContract.Create(work,result);
        Assert.Equal("identity",Assert.Single(quality.Candidates).Kind);
        Assert.Empty(quality.ExistingData.GetProperty("senses").EnumerateArray());
        var mapping=rig.Calls.Where(c=>!c.IsQuality).ToArray();
        Assert.All(mapping,c=>{Assert.DoesNotContain("existingData",c.Body);Assert.DoesNotContain("translationText",c.Body);
            Assert.DoesNotContain("lexiloopIdentity",c.Body);Assert.DoesNotContain("wordLexemeId",c.Body);});
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work,
            result with{Data=result.Data! with{Candidates=[result.Data.Candidates[0] with{Lemma="stehen"}]}}));
    }

    [Theory]
    [InlineData("wrong_form")][InlineData("wrong_pos")][InlineData("wrong_slot")][InlineData("duplicate_ref")]
    [InlineData("too_many")][InlineData("wrong_variant")][InlineData("headword_mismatch")]
    public void RejectsInvalidMappingOrBounds(string scenario)
    {
        var result=Result();var item=result.Data!.Candidates[0];
        item=scenario switch{
            "wrong_form"=>item with{MatchedForm=item.MatchedForm! with{FormText="gehen"}},
            "wrong_pos"=>item with{PartOfSpeechCode="noun"},
            "wrong_slot"=>item with{MatchedForm=item.MatchedForm! with{Mood="unsupported"}},
            "wrong_variant"=>item with{VariantCode="invented"},
            "headword_mismatch"=>item with{MatchType="headword",MatchedForm=null},
            _=>item};
        var items=scenario=="too_many"?Enumerable.Range(1,5).Select(i=>item with{Reference="owner_"+i}).ToArray()
            :scenario=="duplicate_ref"?new[]{item,item}:new[]{item};
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(Request(),result with{Data=new("word",items)}));
    }

    [Fact]
    public void ResolutionRejectsEmbeddedSemanticFieldsAndPreservesDistinctFormAnalyses()
    {
        var result=Result();var json=JsonSerializer.SerializeToNode(result,OpenAiDictionaryTestRig.JsonOptions)!;
        json["data"]!["candidates"]![0]!["senses"]=new JsonArray();
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.Read<DictionaryVerbResolutionResult>(json.ToJsonString()));
        var second=result.Data!.Candidates[0] with{Reference="owner_2",MatchedForm=result.Data.Candidates[0].MatchedForm! with{Person="second",Number="plural"}};
        DictionaryLazyContract.ValidateResult(Request(),result with{Data=new("word",[result.Data.Candidates[0],second])});
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateRequest(Request() with{QueryLanguage="en"}));
    }

    [Fact]
    public async Task ReviewVerdictCannotAuthorizeMappingOrSpendOnCore()
    {
        using var rig=new OpenAiDictionaryTestRig();var request=Request();
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(Result())).ToJsonString()));
        rig.QualityRespond=(call,_)=>{
            if(call.IsCount)return Task.FromResult(rig.DefaultReply(call));
            var q=JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(),OpenAiDictionaryTestRig.JsonOptions)!;
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(
                new DictionaryAiCoreQualityResult(q.SchemaVersion,q.Stage,"completed",new([new("owner_1","review",["ownership_ambiguity"],"Ambiguous binding.")]),[],null))).ToJsonString()));
        };
        var work=await Work(rig,request);
        Assert.Equal("no_supported_result",(await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>rig.Provider.ExecuteLazyAsync(work,default))).ReasonCode);
        Assert.Null(work.CoreQualityApproval);Assert.Equal(4,rig.Calls.Count);
    }

    [Fact]
    public void PrincipalPartProjectionExcludesAuxiliariesUnknownPhrasesAndNonOwnerInfinitives()
    {
        var profile=new DictionaryAiGrammarProfile([], [new("infinitive","known",["gehen","stehen"],null),
            new("present_3sg","known",["geht","geht weg","geht (rare)"],null),new("preterite","known",["ging","ginge"],null),
            new("past_participle","unknown",[],null),new("auxiliary","known",["sein"],null)],[],[]);
        var forms=DictionaryVerbPrincipalForms.From(profile,"gehen");
        Assert.Equal(new[]{"gehen","geht","ging","ginge"},forms.Select(f=>f.FormText));
        var present=Assert.Single(forms.Where(f=>f.FormType=="present_3sg"));
        Assert.Equal(("indicative","present","third","singular"),(present.Mood,present.Tense,present.Person,present.Number));
        Assert.All(forms.Where(f=>f.FormType=="preterite"),f=>Assert.Null(f.Person));
    }

    [Fact]
    public void PrincipalPartGrammarCannotDeclareAuxiliaryAsAnAtomicOwnerForm()
    {
        var request=new DictionaryVerbGrammarSectionRequest("gehen","de","de","en","de-verb-v1","simple",new("principal_parts"),
            new(new("owner","gehen","verb","word",[]),[],[]));
        var result=new DictionaryVerbGrammarSectionResult(DictionaryLazyContract.GrammarSchema,"grammar_morphology","completed",
            new([],[],[new("sein","infinitive",null,null,null,null)],new([],[new("auxiliary","known",["sein"],null)],[],[])),[],null);
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(request,result));
    }
}
