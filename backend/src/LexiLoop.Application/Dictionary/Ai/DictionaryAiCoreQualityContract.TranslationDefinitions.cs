using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed partial class DictionaryAiCoreQualityContract
{
    public const string TranslationDefinitionSchema = "lexiloop-ai-core-quality-v3";
    public const string TranslationDefinitionPromptVersion = "lexiloop-openai-translation-definition-quality-prompt-v1";

    private static IReadOnlyDictionary<string,string> TranslationDefinitionReferences(DictionaryAiStageWork work,object result)
    {
        var used=new HashSet<string>(StringComparer.Ordinal);
        void Collect(JsonElement value)
        {
            if(value.ValueKind==JsonValueKind.String) used.Add(value.GetString()!);
            else if(value.ValueKind==JsonValueKind.Object) foreach(var p in value.EnumerateObject()) Collect(p.Value);
            else if(value.ValueKind==JsonValueKind.Array) foreach(var e in value.EnumerateArray()) Collect(e);
        }
        Collect(JsonSerializer.SerializeToElement(work.Request,work.Request.GetType(),Json));
        Collect(JsonSerializer.SerializeToElement(result,result.GetType(),Json));
        used.UnionWith(DefinitionReferences(work,result).Values);
        var refs=new Dictionary<string,string>(StringComparer.Ordinal); var ordinal=0;
        foreach(var d in DictionaryLazyContract.TranslationDefinitions(result))
        {
            string reference; do {reference="quality_translation_definition_" + ++ordinal;} while(!used.Add(reference));
            refs.Add(d.SenseRef+"\0"+d.TranslationText,reference);
        }
        return refs;
    }

    private static bool ExistingTranslationDefinition(DictionaryAiStageWork work,DictionaryTranslationDefinitionAssessment definition) =>
        DictionaryLazyContract.ExistingTranslationDefinitions(work.Request).Any(d=>d.TranslationRef==definition.TranslationRef && d.Text==definition.Definition.Text);

    private static (JsonElement Existing,IReadOnlyList<DictionaryAiCoreQualityItem> Items) AddTranslationDefinitionQuality(
        DictionaryAiStageWork work,object result,JsonElement existing,List<DictionaryAiCoreQualityItem> items)
    {
        if(!DictionaryLazyContract.IsTranslationDefinition(work.Scope.SchemaVersion)) return(existing,items);
        var refs=TranslationDefinitionReferences(work,result);
        var definitions=DictionaryLazyContract.TranslationDefinitions(result);
        foreach(var d in definitions.Where(d=>d.Definition.AssessmentStatus=="assessed" && !ExistingTranslationDefinition(work,d)))
            items.Add(new(refs[d.SenseRef+"\0"+d.TranslationText],"translation_definition",d.SenseRef,d.Definition.Text!,"en",null,null,null,null));
        var node=JsonNode.Parse(existing.GetRawText())!.AsObject();
        node["definitionProfile"]=DictionaryLazyContract.TranslationDefinitionProfile;
        node["translationDefinitionBindings"]=JsonSerializer.SerializeToNode(definitions.Select(d=>new
        {reference=refs[d.SenseRef+"\0"+d.TranslationText],d.SenseRef,d.TranslationRef,d.TranslationText,d.Definition}),Json);
        return(JsonSerializer.SerializeToElement(node,Json),items);
    }

    private void ValidateTranslationQuality(DictionaryAiCoreQualityRequest request)
    {
        var core=request.ParentSchemaVersion==DictionaryLazyContract.CoreV3Schema;
        if(!core && request.ParentSchemaVersion!=DictionaryLazyContract.DetailsV3Schema
            || request.ExistingData.GetProperty("definitionProfile").GetString()!=DictionaryLazyContract.TranslationDefinitionProfile) throw Reject("invalid_request");
        var node=JsonNode.Parse(request.ExistingData.GetRawText())!.AsObject(); node["definitionProfile"]=DictionaryLazyContract.DefinitionProfile;
        ValidateReferenceQuality(request with {ParentSchemaVersion=core?DictionaryLazyContract.CoreV2Schema:DictionaryLazyContract.DetailsV2Schema,
            ExistingData=JsonSerializer.SerializeToElement(node,Json),Candidates=request.Candidates.Select(i=>i.Kind=="translation_definition"?i with {Kind="reference_definition"}:i).ToArray()});
        var bindings=request.ExistingData.GetProperty("translationDefinitionBindings").EnumerateArray().ToArray();
        var refs=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in request.Candidates.Where(i=>i.Kind=="translation_definition"))
        {
            var matches=bindings.Where(b=>b.GetProperty("reference").GetString()==item.Reference).ToArray();
            if(matches.Length!=1 || !refs.Add(item.Reference)) throw Reject("invalid_references");
            var b=matches[0]; var senseRef=b.GetProperty("senseRef").GetString(); var text=b.GetProperty("translationText").GetString();
            if(senseRef!=item.ParentSenseRef || b.GetProperty("definition").GetProperty("text").GetString()!=item.Text) throw Reject("invalid_request");
            var senses=core?request.ExistingData.GetProperty("owners").EnumerateArray().SelectMany(o=>o.GetProperty("senses").EnumerateArray())
                :request.ExistingData.GetProperty("senses").EnumerateArray().AsEnumerable();
            var sense=senses.SingleOrDefault(s=>s.GetProperty("reference").GetString()==senseRef);
            if(sense.ValueKind!=JsonValueKind.Object || !sense.GetProperty("translations").EnumerateArray().Any(t=>t.GetProperty("translationText").GetString()==text
                && (core || t.GetProperty("reference").GetString()==b.GetProperty("translationRef").GetString()))) throw Reject("invalid_request");
        }
    }

    public static bool TranslationDefinitionApproved(DictionaryAiStageWork work,object result,DictionaryTranslationDefinitionAssessment definition)
    {
        if(definition.Definition.AssessmentStatus!="assessed") return false;
        if(ExistingTranslationDefinition(work,definition)) return true;
        var reference=TranslationDefinitionReferences(work,result)[definition.SenseRef+"\0"+definition.TranslationText];
        return Verification(work,result).Data?.CandidateAssessments.Any(a=>a.Reference==reference && a.Verdict=="pass")==true;
    }
}
