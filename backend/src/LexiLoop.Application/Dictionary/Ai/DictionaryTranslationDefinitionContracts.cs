namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryTranslationDefinitionContext(string SenseRef, string TranslationRef, string LanguageCode, string Text);
public sealed record DictionaryTranslationDefinitionTarget(string SenseRef, string TranslationRef, string TranslationText);
public sealed record DictionaryTranslationDefinitionAssessment(string SenseRef, string TranslationText, string? TranslationRef,
    DictionaryReferenceDefinitionAssessment Definition);

public sealed record DictionaryVerbCoreV3Request(string QueryText, string QueryLanguage, string LearningLanguage,
    string ReferenceLanguage, string CompletenessProfileVersion, string PageReference, int PageNumber,
    IReadOnlyList<DictionaryVerbCoreContext> ExistingData, IReadOnlyList<DictionaryTranslationDefinitionContext> ExistingTranslationDefinitions)
    : DictionaryVerbCoreV2Request(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage, CompletenessProfileVersion,
        PageReference, PageNumber, ExistingData, [])
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? DefinitionSetPolicy { get; init; }
    public override string SchemaVersion => DictionaryLazyContract.CoreV3Schema;
    public DictionaryVerbCoreV2Request ToV2() => new(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage,
        CompletenessProfileVersion, PageReference, PageNumber, ExistingData, []);
}
public sealed record DictionaryVerbCoreV3Result(string SchemaVersion, string Stage, string Status, DictionaryVerbCoreV2Data? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode,
    IReadOnlyList<DictionaryTranslationDefinitionAssessment> TranslationDefinitions)
    : DictionaryVerbCoreV2Result(SchemaVersion, Stage, Status, Data, CorrectionProposals, ReasonCode)
{
    public DictionaryVerbCoreV2Result ToV2() => new(DictionaryLazyContract.CoreV2Schema, Stage, Status, Data, CorrectionProposals, ReasonCode);
}
public sealed record DictionarySenseDetailsV3Request(string QueryText, string QueryLanguage, string LearningLanguage,
    string ReferenceLanguage, string CompletenessProfileVersion, string VariantCode, DictionaryAiEnrichmentContext ExistingData,
    IReadOnlyList<DictionaryAiExistingRelation> Relations, IReadOnlyList<DictionaryTranslationDefinitionContext> ExistingTranslationDefinitions)
    : DictionarySenseDetailsV2Request(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage, CompletenessProfileVersion,
        VariantCode, ExistingData, Relations, null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? DefinitionSetPolicy { get; init; }
    public IReadOnlyList<DictionaryTranslationDefinitionTarget> RequestedTranslationDefinitions => ExistingData.Senses
        .SelectMany(s=>s.Translations.Where(t=>!ExistingTranslationDefinitions.Any(d=>d.SenseRef==s.Reference && d.TranslationRef==t.Reference))
            .Select(t=>new DictionaryTranslationDefinitionTarget(s.Reference,t.Reference,t.TranslationText))).ToArray();
    public override string SchemaVersion => DictionaryLazyContract.DetailsV3Schema;
    public DictionarySenseDetailsV2Request ToV2() => new(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage,
        CompletenessProfileVersion, VariantCode, ExistingData, Relations, null) { ExistingDetailsReady = ExistingDetailsReady };
}
public sealed record DictionarySenseDetailsV3Result(string SchemaVersion, string Stage, string Status, DictionarySenseDetailsV2Data? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode,
    IReadOnlyList<DictionaryTranslationDefinitionAssessment> TranslationDefinitions)
    : DictionarySenseDetailsV2Result(SchemaVersion, Stage, Status, Data, CorrectionProposals, ReasonCode)
{
    public DictionarySenseDetailsV2Result ToV2() => new(DictionaryLazyContract.DetailsV2Schema, Stage, Status, Data, CorrectionProposals, ReasonCode);
}

public static partial class DictionaryLazyContract
{
    public const string CoreV3Schema = "lexiloop-ai-verb-core-v3";
    public const string DetailsV3Schema = "lexiloop-ai-sense-details-v3";
    public const string TranslationDefinitionProfile = "translation-definition-v1";
    public const string PendingDefinitionSetsPolicy = "pending-definition-sets-v2";
    public static bool AllowsPendingDefinitionSets(object request) => request switch
    {
        DictionaryVerbCoreV3Request core => core.DefinitionSetPolicy == PendingDefinitionSetsPolicy,
        DictionarySenseDetailsV3Request details => details.DefinitionSetPolicy == PendingDefinitionSetsPolicy,
        _ => false
    };
    public static bool DefinitionSetIsComplete(object request, object result) => (request, result) switch
    {
        (DictionarySenseDetailsV3Request details, DictionarySenseDetailsV3Result { Data: not null } focus) =>
            details.RequestedTranslationDefinitions.All(t=>focus.TranslationDefinitions.Any(d=>d.SenseRef==t.SenseRef
                && d.TranslationRef==t.TranslationRef && d.TranslationText==t.TranslationText)),
        (DictionaryVerbCoreV3Request, DictionaryVerbCoreV3Result core) =>
            core.TranslationDefinitions.Count==(core.Data?.Candidates.Sum(o=>o.Senses.Sum(s=>s.Translations.Count)) ?? 0),
        _ => TranslationDefinitions(result).Count==0
    };
    public static bool IsTranslationDefinition(string schema) => schema is CoreV3Schema or DetailsV3Schema;
    public static IReadOnlyList<DictionaryTranslationDefinitionAssessment> TranslationDefinitions(object result) => result switch
    { DictionaryVerbCoreV3Result core => core.TranslationDefinitions, DictionarySenseDetailsV3Result details => details.TranslationDefinitions, _ => [] };
    public static IReadOnlyList<DictionaryTranslationDefinitionContext> ExistingTranslationDefinitions(object request) => request switch
    { DictionaryVerbCoreV3Request core => core.ExistingTranslationDefinitions, DictionarySenseDetailsV3Request details => details.ExistingTranslationDefinitions, _ => [] };

    private static void ValidateTranslationRequest(object request)
    {
        var policy = request switch { DictionaryVerbCoreV3Request c => c.DefinitionSetPolicy,
            DictionarySenseDetailsV3Request d => d.DefinitionSetPolicy, _ => null };
        Require(policy is null or PendingDefinitionSetsPolicy, "invalid_request", "translation_definition_policy");
        IEnumerable<DictionaryAiSenseContext> senses; string language;
        if (request is DictionaryVerbCoreV3Request core) { ValidateRequest(core.ToV2()); senses=core.ExistingData.SelectMany(o=>o.Senses); language=core.ReferenceLanguage; }
        else if (request is DictionarySenseDetailsV3Request details) { ValidateRequest(details.ToV2()); senses=details.ExistingData.Senses; language=details.ReferenceLanguage; }
        else throw new DictionaryAiContractException("invalid_request");
        var contexts=ExistingTranslationDefinitions(request);
        Require(contexts is not null && contexts.Count<=4096 && contexts.Select(d=>d.TranslationRef).Distinct().Count()==contexts.Count);
        foreach(var d in contexts) Require(d is not null && d.LanguageCode==language && Text(d.Text,512)
            && senses.Any(s=>s.Reference==d.SenseRef && s.Translations.Any(t=>t.Reference==d.TranslationRef && t.TranslationLanguage==language)));
    }

    private static void ValidateTranslationResult(object request, object result)
    {
        var expected=new List<(string Sense,string Text,string? Ref,string? ExistingSense)>();
        if (request is DictionaryVerbCoreV3Request core && result is DictionaryVerbCoreV3Result value)
        {
            Require(value.SchemaVersion==CoreV3Schema,rule:"translation_core_schema"); ValidateResult(core.ToV2(),value.ToV2());
            foreach(var owner in value.Data?.Candidates ?? []) foreach(var sense in owner.Senses)
            {
                Require(sense.ReferenceDefinition.AssessmentStatus=="uncertain" && sense.ReferenceDefinition.ReasonCode=="missing_context",
                    rule:"translation_compatibility_definition");
                foreach(var t in sense.Translations) expected.Add((sense.Reference,t.TranslationText,
                    core.ExistingData.SelectMany(o=>o.Senses).SingleOrDefault(s=>s.Reference==sense.ExistingSenseRef)?.Translations.SingleOrDefault(x=>x.TranslationText==t.TranslationText)?.Reference,sense.ExistingSenseRef));
            }
        }
        else if (request is DictionarySenseDetailsV3Request details && result is DictionarySenseDetailsV3Result valueDetails)
        {
            Require(valueDetails.SchemaVersion==DetailsV3Schema,rule:"translation_details_schema"); ValidateResult(details.ToV2(),valueDetails.ToV2());
            if(valueDetails.Data is not null)
            {
                Require(valueDetails.Data.ReferenceDefinition.AssessmentStatus=="uncertain" && valueDetails.Data.ReferenceDefinition.ReasonCode=="missing_context",
                    rule:"translation_compatibility_definition");
                foreach(var s in details.ExistingData.Senses) foreach(var t in s.Translations) expected.Add((s.Reference,t.TranslationText,t.Reference,s.Reference));
            }
        }
        else throw new DictionaryAiContractException("invalid_candidate");
        var incoming=TranslationDefinitions(result);
        Require(incoming is not null && (AllowsPendingDefinitionSets(request) || request is DictionarySenseDetailsV3Request
            ? incoming.Count<=expected.Count : incoming.Count==expected.Count),rule:"translation_definition_count");
        foreach(var d in incoming)
        {
            Require(d is not null,rule:"translation_definition_item"); var index=expected.FindIndex(e=>e.Sense==d.SenseRef && e.Text==d.TranslationText && e.Ref==d.TranslationRef);
            Require(index>=0,rule:"translation_definition_binding"); var bound=expected[index]; expected.RemoveAt(index); DefinitionAssessment(d.Definition,"en");
            var current=ExistingTranslationDefinitions(request).SingleOrDefault(x=>x.SenseRef==bound.ExistingSense && x.TranslationRef==d.TranslationRef);
            Require(current is null || d.Definition.AssessmentStatus=="uncertain" || d.Definition.Text==current.Text,
                rule:"translation_definition_immutable");
        }
        if(request is DictionarySenseDetailsV3Request && !AllowsPendingDefinitionSets(request))
            Require(DefinitionSetIsComplete(request,result),rule:"translation_definition_count");
    }

    public static DictionaryAiStageOutcome ReadTranslationReview(DictionaryAiStageWork work,string payload, DictionaryCorrectionProvenance provenance,Guid captureId)
    {
        var result=Read<DictionarySenseDetailsV3Result>(payload); var request=(DictionarySenseDetailsV3Request)work.Request;
        Require(result.SchemaVersion==DetailsV3Schema && result.Stage=="lexical_relations");
        ValidateRequest(request);
        Require(result.TranslationDefinitions is not null && (result.Data is not null || result.TranslationDefinitions.Count==0));
        var legacy=work with { Request=request.ToV2(), Scope=work.Scope with {SchemaVersion=DetailsV2Schema} };
        var outcome=ReadReferenceReview(legacy,DictionaryAiCoreQualityContract.Payload(result.ToV2()),provenance,captureId);
        if(outcome is DictionaryAiReviewRequired review) return new DictionaryAiReviewRequired(work,captureId,review.Suggestions,provenance);
        if(outcome is DictionaryAiUncertaintyReviewRequired uncertain) return new DictionaryAiUncertaintyReviewRequired(work,captureId,uncertain.FailureDetails,provenance);
        ValidateResult(request,result);
        return outcome is DictionaryAiAcceptedStage ? new DictionaryAiAcceptedStage(result) : outcome;
    }
}
