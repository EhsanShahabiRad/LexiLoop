using System.Text.Json;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed partial class DictionaryAiCoreQualityContract
{
    public const string ReferenceSchemaVersion = "lexiloop-ai-core-quality-v2";
    public const string ReferencePromptVersion = "lexiloop-openai-core-quality-prompt-v3";
    public const string ReferenceLimitsVersion = "lexiloop-ai-core-quality-limits-v2";
    public static string WireFor(string parent) => DictionaryLazyContract.IsTranslationDefinition(parent) ? TranslationDefinitionSchema : DictionaryLazyContract.IsReferenceDefinition(parent) ? ReferenceSchemaVersion : SchemaVersion;
    public static string PromptFor(string parent) => DictionaryLazyContract.IsTranslationDefinition(parent) ? TranslationDefinitionPromptVersion : DictionaryLazyContract.IsReferenceDefinition(parent) ? ReferencePromptVersion : PromptVersion;
    public static string LimitsFor(string parent) => DictionaryLazyContract.IsReferenceDefinition(parent) ? ReferenceLimitsVersion : LimitsVersion;
    public static bool Required(DictionaryAiStageWork work, object candidate) => candidate is DictionarySenseDetailsV3Result translated
        ? translated.Status=="completed" && translated.TranslationDefinitions.Any(d=>d.Definition.AssessmentStatus=="assessed" && !ExistingTranslationDefinition(work,d))
        : candidate is DictionarySenseDetailsV2Result detail
        ? detail is {Status:"completed",Data.ReferenceDefinition.AssessmentStatus:"assessed"}
            && work.Request is DictionarySenseDetailsV2Request {ExistingDefinition:null}
        : Required(candidate);

    private static DictionaryAiStageWork LegacyCoreWork(DictionaryAiStageWork work) => work with
    {Request=((DictionaryVerbCoreV2Request)work.Request).ToLegacy(), Scope=work.Scope with {SchemaVersion=DictionaryLazyContract.CoreSchema}};

    private static DictionaryAiCoreQualityRequest CreateReferenceQuality(DictionaryAiStageWork work,object candidate)
    {
        DictionaryLazyContract.ValidateResult(work.Request,candidate);
        var items=new List<DictionaryAiCoreQualityItem>();
        var definitionRefs=DefinitionReferences(work,candidate);
        JsonElement existing;
        if(work.Request is DictionaryVerbCoreV2Request input && candidate is DictionaryVerbCoreV2Result core)
        {
            var legacy=CreateCompactQuality(LegacyCoreWork(work),input.ToLegacy(),core.ToLegacy());
            items.AddRange(legacy.Candidates);
            foreach(var owner in core.Data!.Candidates)
            foreach(var sense in owner.Senses)
                if(sense.ReferenceDefinition.AssessmentStatus=="assessed"
                    && !input.ExistingDefinitions.Any(d=>d.SenseRef==sense.ExistingSenseRef))
                    items.Add(new(definitionRefs[sense.Reference],"reference_definition",sense.ExistingSenseRef??sense.Reference,
                        sense.ReferenceDefinition.Text!,input.ReferenceLanguage,null,null,null,null));
            existing=JsonSerializer.SerializeToElement(new {lemma=input.QueryText,partOfSpeechCode="verb",
                senses=input.ExistingData.SelectMany(o=>o.Senses),owners=core.Data.Candidates,
                existingDefinitions=input.ExistingDefinitions,definitionProfile=DictionaryLazyContract.DefinitionProfile},Json);
        }
        else if(work.Request is DictionarySenseDetailsV2Request focus && candidate is DictionarySenseDetailsV2Result details)
        {
            var sense=focus.ExistingData.Senses.Single();
            if(details.Data!.ReferenceDefinition.AssessmentStatus=="assessed" && Required(work,details)) items.Add(new(definitionRefs[sense.Reference],"reference_definition",sense.Reference,
                details.Data!.ReferenceDefinition.Text!,focus.ReferenceLanguage,null,null,null,null));
            existing=JsonSerializer.SerializeToElement(new {lemma=focus.QueryText,partOfSpeechCode="verb",
                senses=focus.ExistingData.Senses,owner=focus.ExistingData,existingDefinition=focus.ExistingDefinition,
                definitionProfile=DictionaryLazyContract.DefinitionProfile},Json);
        }
        else throw Reject("invalid_request");
        (existing,var translatedItems)=AddTranslationDefinitionQuality(work,candidate,existing,items);
        var request=new DictionaryAiCoreQualityRequest(WireFor(work.Scope.SchemaVersion),work.Scope.Stage,work.Scope.SchemaVersion,
            "de-verb-v1",work.Scope.QueryLanguage,"de","en",existing,translatedItems);
        new DictionaryAiCoreQualityContract().ValidateRequest(request);
        return request;
    }

    private static IReadOnlyDictionary<string,string> DefinitionReferences(DictionaryAiStageWork work,object candidate)
    {
        IEnumerable<string> selected;
        var used=new HashSet<string>(StringComparer.Ordinal);
        if(work.Request is DictionaryVerbCoreV2Request request && candidate is DictionaryVerbCoreV2Result core)
        {
            used.UnionWith(request.ExistingData.Select(o=>o.Reference));
            used.UnionWith(request.ExistingData.SelectMany(o=>o.Senses.Select(s=>s.Reference)
                .Concat(o.Senses.SelectMany(s=>s.Translations.Select(t=>t.Reference)))));
            used.UnionWith(core.Data!.Candidates.Select(o=>o.Reference));
            selected=core.Data.Candidates.SelectMany(o=>o.Senses.Select(s=>s.Reference));
        }
        else if(work.Request is DictionarySenseDetailsV2Request focus)
        {
            used.Add(focus.ExistingData.LexemeRef);
            used.UnionWith(focus.ExistingData.Senses.SelectMany(s=>s.Translations.Select(t=>t.Reference)));
            used.UnionWith(focus.Relations.Select(r=>r.Reference));
            selected=focus.ExistingData.Senses.Select(s=>s.Reference);
        }
        else throw Reject("invalid_request");
        var senses=selected.ToArray();used.UnionWith(senses);
        var result=new Dictionary<string,string>(StringComparer.Ordinal);var ordinal=0;
        foreach(var sense in senses)
        {
            string reference;
            do { reference="quality_definition_" + ++ordinal; } while(!used.Add(reference));
            result.Add(sense,reference);
        }
        return result;
    }

    private void ValidateReferenceQuality(DictionaryAiCoreQualityRequest request)
    {
        if(DictionaryLazyContract.IsTranslationDefinition(request.ParentSchemaVersion)) { ValidateTranslationQuality(request); return; }
        if(request.LearningLanguage!="de" || request.ReferenceLanguage!="en" || request.QueryLanguage is not ("de" or "en")
            || request.CompletenessProfileVersion!="de-verb-v1"
            || (request.ParentSchemaVersion,request.Stage) is not ((DictionaryLazyContract.CoreV2Schema,"query_resolution") or (DictionaryLazyContract.DetailsV2Schema,"lexical_relations"))
            || request.ExistingData.ValueKind!=JsonValueKind.Object || !request.ExistingData.TryGetProperty("lemma",out var lemma) || !Guard.IsText(lemma.GetString())
            || request.ExistingData.GetProperty("partOfSpeechCode").GetString()!="verb"
            || request.ExistingData.GetProperty("definitionProfile").GetString()!=DictionaryLazyContract.DefinitionProfile
            || request.Candidates is not {Count:>=1 and <=576}) throw Reject("invalid_request");
        var senses=request.ExistingData.GetProperty("senses").EnumerateArray().Select(s=>s.GetProperty("reference").GetString()!).ToHashSet(StringComparer.Ordinal);
        foreach(var s in request.Candidates.Where(i=>i.Kind=="sense")) senses.Add(s.Reference);
        var refs=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in request.Candidates)
        {
            if(item is null || !DictionaryAiComponentContractGuard.IsReference(item.Reference) || !refs.Add(item.Reference)) throw Reject("invalid_references");
            if(item.Kind=="reference_definition")
            {
                if(item.Language!=request.ReferenceLanguage || item.ParentSenseRef is null || !senses.Contains(item.ParentSenseRef)
                    || !Guard.IsText(item.Text) || item.Text.Length>512 || item.UsageNote is not null || item.RegisterLabel is not null
                    || item.DomainLabel is not null || item.TargetLookup is not null) throw Reject("invalid_request");
            }
            else if(request.ParentSchemaVersion!=DictionaryLazyContract.CoreV2Schema) throw Reject("invalid_request");
        }
        var baseItems=request.Candidates.Where(i=>i.Kind!="reference_definition").ToArray();
        if(baseItems.Length>0) ValidateRequest(request with {SchemaVersion=SchemaVersion,ParentSchemaVersion=DictionaryLazyContract.CoreSchema,Candidates=baseItems});
        EnsureEvidenceBound(request.Candidates,null);
    }

    private static DictionaryAiCoreQualityResult Verification(DictionaryAiStageWork work,object candidate)
    {
        RequireApproval(work,candidate);
        return new DictionaryAiCoreQualityContract().ReadResponse(Create(work,candidate),work.CoreQualityApproval!.Verification);
    }
    public static DictionaryVerbCoreV2Result ApprovedReferenceCore(DictionaryAiStageWork work,DictionaryVerbCoreV2Result original)
    {
        var verification=Verification(work,original);
        return SelectReferenceCore(work,original,verification);
    }
    private static DictionaryVerbCoreV2Result SelectReferenceCore(DictionaryAiStageWork work,DictionaryVerbCoreV2Result original,DictionaryAiCoreQualityResult verification)
    {
        var selected=SelectCompactBundles(LegacyCoreWork(work),original.ToLegacy(),verification).Data!.Candidates;
        return original with {Data=original.Data! with {Candidates=original.Data.Candidates.Select(o=>o with
        {Senses=o.Senses.Where(s=>selected.Any(c=>c.Reference==o.Reference&&c.Senses.Any(x=>x.Reference==s.Reference))).ToArray()})
            .Where(o=>o.Senses.Count>0).ToArray()}};
    }
    public static bool DefinitionApproved(DictionaryAiStageWork work,object original,string senseRef)
    {
        if(!Required(work,original)) return false;
        return Verification(work,original).Data?.CandidateAssessments.Any(a=>a.Reference==DefinitionReferences(work,original)[senseRef]&&a.Verdict=="pass")==true;
    }
    private static string ReferenceAcceptance(DictionaryAiStageWork work,object candidate,DictionaryAiCoreQualityResult verification)
    {
        var incomplete = DictionaryLazyContract.AllowsPendingDefinitionSets(work.Request)
            && !DictionaryLazyContract.DefinitionSetIsComplete(work.Request,candidate);
        if(candidate is DictionarySenseDetailsV2Result) return Passed(verification)&&!incomplete?"passed":"partial";
        var core=(DictionaryVerbCoreV2Result)candidate;
        var selected=SelectReferenceCore(work,core,verification);
        if(selected.Data!.Candidates.Count==0) return "review";
        return Passed(verification)&&!incomplete?"passed":"partial";
    }
}
