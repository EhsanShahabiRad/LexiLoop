using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryReferenceDefinitionTests
{
    internal static DictionaryVerbCoreV2Request CoreRequest() => new("machen","de","de","en","de-verb-v1",
        "page_2",2,[new("lexeme_1","machen","simple",[])],[]);
    internal static DictionaryVerbCoreV2Result Core(DictionaryVerbCoreResult? old = null)
    {
        old ??= DictionaryCompactBundleQualityTests.Candidate();
        var definitions = new[] {"to produce or create something","to perform an action","to cause something to happen","to carry out work"};
        return new(DictionaryLazyContract.CoreV2Schema,old.Stage,old.Status,new(old.Data!.InputKind,
            old.Data.Candidates.Select(o=>new DictionaryVerbCoreV2Candidate(o.Reference,o.ExistingLexemeRef,o.Lemma,
                o.PartOfSpeechCode,o.EntryKind,o.VariantCode,o.MatchType,o.MatchedForm,o.Senses.Select((s,i)=>
                    new DictionaryVerbCoreV2Sense(s.Reference,s.ExistingSenseRef,s.DefinitionText,s.UsageNote,s.RegisterLabel,
                        s.DomainLabel,s.Translations,new("assessed","en",definitions[i],null))).ToArray())).ToArray(),old.Data.Continuation),[],null);
    }
    internal static DictionarySenseDetailsV2Request Focus() => new("sein","de","de","en","de-verb-v1","simple",
        new("lexeme_1","sein","verb","word",[new("sense_1","existieren; vorhanden sein","de",null,null,null,
            [new("translation_1","be","en",null,null)])]),[],null);
    internal static DictionarySenseDetailsV2Result Details(DictionarySenseDetailsV2Request request,
        DictionaryReferenceDefinitionAssessment? definition = null) => new(DictionaryLazyContract.DetailsV2Schema,
        "lexical_relations","completed",new("assessed",null,
            request.ExistingData.Senses.Single().Translations.Select(t=>new DictionarySenseTranslationNote(t.Reference,"assessed",null)).ToArray(),
            [new(request.ExistingData.Senses.Single().Reference,"synonym","assessed",[],[]),
             new(request.ExistingData.Senses.Single().Reference,"antonym","assessed",[],[])],
            definition??new("assessed","en","to exist or be present",null)),[],null);

    internal static void Respond(OpenAiDictionaryTestRig rig,object candidate,Func<DictionaryAiCoreQualityItem,string>? verdict=null)
    {
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(DictionaryAiCoreQualityContract.Payload(candidate)).ToJsonString()));
        rig.QualityRespond=(call,_)=>
        {
            if(call.IsCount)return Task.FromResult(rig.DefaultReply(call));
            var request=JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(),OpenAiDictionaryTestRig.JsonOptions)!;
            var result=new DictionaryAiCoreQualityResult(request.SchemaVersion,request.Stage,"completed",new(request.Candidates.Select(i=>
            {
                var v=verdict?.Invoke(i)??"pass";
                return new DictionaryAiCoreQualityAssessment(i.Reference,v,v=="pass"?[]:["wrong_language"],v=="pass"?null:"Synthetic independent review.");
            }).ToArray()),[],null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        };
    }

    [Theory]
    [InlineData("review")]
    [InlineData("reject")]
    [InlineData("uncertain")]
    public async Task HeldDefinitionDoesNotHoldItsAcceptedCoreBundle(string verdict)
    {
        using var rig=new OpenAiDictionaryTestRig();var original=Core();var work=await rig.WorkAsync(CoreRequest());
        Respond(rig,original,i=>i.Kind=="reference_definition"&&i.Text.Contains("create")?verdict:"pass");
        var result=Assert.IsType<DictionaryVerbCoreV2Result>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal(4,DictionaryAiCoreQualityContract.ApprovedReferenceCore(work,result).Data!.Candidates[0].Senses.Count);
        Assert.False(DictionaryAiCoreQualityContract.DefinitionApproved(work,result,"sense_make"));
        Assert.True(DictionaryAiCoreQualityContract.DefinitionApproved(work,result,"sense_do"));
        var request=DictionaryAiCoreQualityContract.Create(work,result);
        Assert.Equal(DictionaryAiCoreQualityContract.ReferenceSchemaVersion,request.SchemaVersion);
        Assert.Equal(4,request.Candidates.Count(i=>i.Kind=="sense"));
        Assert.Equal(6,request.Candidates.Count(i=>i.Kind=="translation"));
        Assert.Equal(4,request.Candidates.Count(i=>i.Kind=="reference_definition"));
        Assert.All(request.Candidates.Where(i=>i.Kind=="reference_definition"),i=>Assert.Equal("en",i.Language));
        Assert.All(request.Candidates.Where(i=>i.Kind=="sense"),i=>Assert.Equal("de",i.Language));
        Assert.Equal(4,rig.Calls.Count);Assert.All(rig.Provider.Usage,u=>Assert.True(u.IsSettled));
        Assert.Equal("partial",DictionaryAiCoreQualityContract.AcceptanceState(work,result,
            new DictionaryAiCoreQualityContract().ReadResponse(request,rig.Authorizer.QualityRecords.Last().Verification!)));
    }

    [Fact]
    public async Task NonpassBaseTranslationStillHoldsWholeBundleWithPassingDefinition()
    {
        using var rig=new OpenAiDictionaryTestRig();var original=Core();var work=await rig.WorkAsync(CoreRequest());
        Respond(rig,original,i=>i.Kind=="translation"&&i.Text=="create"?"review":"pass");
        await rig.Provider.ExecuteLazyAsync(work,default);
        var accepted=DictionaryAiCoreQualityContract.ApprovedReferenceCore(work,original);
        Assert.DoesNotContain(accepted.Data!.Candidates[0].Senses,s=>s.Reference=="sense_make");
        Assert.Equal(3,accepted.Data.Candidates[0].Senses.Count);
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work,accepted));
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(
            work with {Request=CoreRequest() with {PageNumber=3}},original));
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(
            work with {Permit=work.Permit with {LeaseToken=Guid.NewGuid()}},original));
        var mutated=original with {Data=original.Data! with {Candidates=[original.Data.Candidates[0] with
            {Senses=[original.Data.Candidates[0].Senses[0] with {ReferenceDefinition=new("assessed","en","tampered definition",null)}]}]}};
        Assert.Throws<DictionaryAiProviderException>(()=>DictionaryAiCoreQualityContract.RequireApproval(work,mutated));
    }

    [Fact]
    public async Task MatchedFormRemainsPartOfEveryBaseBundleProof()
    {
        using var rig=new OpenAiDictionaryTestRig();var old=DictionaryCompactBundleQualityTests.Candidate();
        old=old with {Data=old.Data! with {Candidates=[old.Data.Candidates[0] with {MatchType="inflected_form",
            MatchedForm=new("macht","finite","indicative","present","third","singular")} ]}};
        var work=await rig.WorkAsync(CoreRequest() with {QueryText="macht"});Respond(rig,Core(old),i=>i.Kind=="form"?"review":"pass");
        await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Null(work.CoreQualityApproval);
    }

    [Theory]
    [InlineData("pass")]
    [InlineData("review")]
    public async Task FocusVerifiesOnlyOneDefinitionAgainstItsCanonicalSense(string verdict)
    {
        using var rig=new OpenAiDictionaryTestRig();var input=Focus();var original=Details(input);var work=await rig.WorkAsync(input);
        Respond(rig,original,_=>verdict);
        var accepted=Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
        Assert.IsType<DictionarySenseDetailsV2Result>(accepted.Result);
        var request=DictionaryAiCoreQualityContract.Create(work,original);var item=Assert.Single(request.Candidates);
        Assert.Equal("reference_definition",item.Kind);Assert.Equal("sense_1",item.ParentSenseRef);
        Assert.Contains("existieren; vorhanden sein",request.ExistingData.GetRawText());
        Assert.Equal(verdict=="pass",DictionaryAiCoreQualityContract.DefinitionApproved(work,original,"sense_1"));
        Assert.Equal(4,rig.Calls.Count);
        var count=rig.Calls[0].Body;var generation=rig.Calls[1].Body;
        Assert.Equal(JsonNode.Parse(count)!["input"]!.GetValue<string>(),JsonNode.Parse(generation)!["input"]!.GetValue<string>());
        Assert.Contains("referenceDefinition",count);Assert.Contains("languageCode",count);
    }

    [Fact]
    public async Task UncertainAndUnchangedDefinitionsHaveNoVerifierCall()
    {
        foreach(var cached in new[]{false,true})
        {
            using var rig=new OpenAiDictionaryTestRig();var input=Focus();
            if(cached)input=input with {ExistingDefinition=new("sense_1","en","to exist or be present",4)};
            var result=Details(input,cached?new("assessed","en","to exist or be present",null):new("uncertain","en",null,"insufficient_confidence"));
            Respond(rig,result);var work=await rig.WorkAsync(input);
            Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work,default));
            Assert.Equal(2,rig.Calls.Count);Assert.Null(work.CoreQualityApproval);Assert.Empty(rig.Authorizer.QualityRecords);
        }
    }

    [Fact]
    public void StrictWireLanguageScopeLengthNormalizationAndExistingDataGuards()
    {
        var request=Focus();var valid=Details(request);DictionaryLazyContract.ValidateResult(request,valid);
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.Read<DictionarySenseDetailsResult>(OpenAiDictionaryTestRig.Json(valid)));
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.Read<DictionaryVerbCoreResult>(OpenAiDictionaryTestRig.Json(Core())));
        foreach(var d in new[]{new DictionaryReferenceDefinitionAssessment("assessed","de","existieren",null),
            new("assessed","en",new string('x',513),null),new("assessed","en"," bad ",null),
            new("assessed","en","e\u0301",null),new("uncertain","en","guessed","insufficient_confidence"),
            new("uncertain","en",null,"invented_reason"),new("assessed","en","valid","insufficient_confidence")})
            Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(request,Details(request,d)));
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateRequest(request with {ExistingDefinition=new("foreign_sense","en","text",1)}));
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateRequest(request with {ExistingDefinition=new("sense_1","fr","text",1)}));
        var current=request with {ExistingDetailsReady=true};
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(current,valid with {Data=valid.Data! with {UsageNote="new note"}}));
    }

    [Fact]
    public void DefinitionV2RejectsOldProofAndDoesNotConvertEnglishDefinitionCorrectionsIntoSourcePatches()
    {
        var input=Focus();var result=Details(input);var work=DictionaryCorrectionContractTests.Work(input);
        var request=DictionaryAiCoreQualityContract.Create(work,result);
        var oldProof=new DictionaryAiCoreQualityResult(DictionaryAiCoreQualityContract.SchemaVersion,request.Stage,"completed",
            new(request.Candidates.Select(c=>new DictionaryAiCoreQualityAssessment(c.Reference,"pass",[],null)).ToArray()),[],null);
        Assert.Throws<DictionaryAiContractException>(()=>work.ApproveCoreQuality(result,oldProof));
        var correction=result with {CorrectionProposals=[new("sense_1","meaning_mismatch","a replacement learner definition","en")]};
        var provenance=new DictionaryCorrectionProvenance("openai","synthetic",null,"synthetic-v1","synthetic-v1");
        Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ReadReferenceReview(work,OpenAiDictionaryTestRig.Json(correction),provenance,Guid.NewGuid()));
        correction=correction with {CorrectionProposals=[new("sense_1","meaning_mismatch","vorhanden sein","de")]};
        var review=Assert.IsType<DictionaryAiReviewRequired>(DictionaryLazyContract.ReadReferenceReview(work,OpenAiDictionaryTestRig.Json(correction),provenance,Guid.NewGuid()));
        Assert.Same(work,review.Work);
    }

    [Fact]
    public async Task MaximumLengthAndCollidingSenseReferencesRemainOpaqueAndUnique()
    {
        using var rig=new OpenAiDictionaryTestRig();var result=Core();var owner=result.Data!.Candidates[0];
        result=result with {Data=result.Data with {Candidates=[owner with {Senses=[owner.Senses[0] with {Reference="quality_definition_1"},
            owner.Senses[1] with {Reference="s"+new string('x',63)}]}]}};
        var work=await rig.WorkAsync(CoreRequest());var proof=DictionaryAiCoreQualityContract.Create(work,result);
        Assert.Equal(proof.Candidates.Count,proof.Candidates.Select(i=>i.Reference).Distinct().Count());
        Assert.All(proof.Candidates,i=>Assert.InRange(i.Reference.Length,1,64));
    }
}
