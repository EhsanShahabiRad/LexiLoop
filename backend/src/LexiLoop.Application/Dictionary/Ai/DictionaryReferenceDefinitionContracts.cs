using System.Text.Json;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryReferenceDefinitionAssessment(string AssessmentStatus, string LanguageCode, string? Text, string? ReasonCode);
public sealed record DictionaryReferenceDefinitionContext(string SenseRef, string LanguageCode, string Text, int ContentRevision);

public record DictionaryVerbCoreV2Request(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion,
    string PageReference, int PageNumber, IReadOnlyList<DictionaryVerbCoreContext> ExistingData,
    IReadOnlyList<DictionaryReferenceDefinitionContext> ExistingDefinitions)
{
    public virtual string SchemaVersion => DictionaryLazyContract.CoreV2Schema;
    public string Stage => "query_resolution";
    public DictionaryVerbCoreRequest ToLegacy() => new(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage,
        CompletenessProfileVersion, PageReference, PageNumber, ExistingData);
}
public sealed record DictionaryVerbCoreV2Sense(string Reference, string? ExistingSenseRef, string DefinitionText,
    string? UsageNote, string? RegisterLabel, string? DomainLabel, IReadOnlyList<DictionaryVerbCoreTranslation> Translations,
    DictionaryReferenceDefinitionAssessment ReferenceDefinition)
{
    public DictionaryVerbCoreSense ToLegacy() => new(Reference, ExistingSenseRef, DefinitionText, UsageNote, RegisterLabel, DomainLabel, Translations);
}
public sealed record DictionaryVerbCoreV2Candidate(string Reference, string? ExistingLexemeRef, string Lemma,
    string PartOfSpeechCode, string EntryKind, string VariantCode, string MatchType,
    DictionaryAiAtomicForm? MatchedForm, IReadOnlyList<DictionaryVerbCoreV2Sense> Senses)
{
    public DictionaryVerbCoreCandidate ToLegacy() => new(Reference, ExistingLexemeRef, Lemma, PartOfSpeechCode,
        EntryKind, VariantCode, MatchType, MatchedForm, Senses.Select(s => s.ToLegacy()).ToArray());
}
public sealed record DictionaryVerbCoreV2Data(string InputKind, IReadOnlyList<DictionaryVerbCoreV2Candidate> Candidates, string Continuation);
public record DictionaryVerbCoreV2Result(string SchemaVersion, string Stage, string Status,
    DictionaryVerbCoreV2Data? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode)
{
    public DictionaryVerbCoreResult ToLegacy() => new(DictionaryLazyContract.CoreSchema, Stage, Status,
        Data is null ? null : new(Data.InputKind, Data.Candidates.Select(c => c.ToLegacy()).ToArray(), Data.Continuation), CorrectionProposals, ReasonCode);
}
public record DictionarySenseDetailsV2Request(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion, string VariantCode,
    DictionaryAiEnrichmentContext ExistingData, IReadOnlyList<DictionaryAiExistingRelation> Relations,
    DictionaryReferenceDefinitionContext? ExistingDefinition)
{
    public bool ExistingDetailsReady { get; init; }
    public virtual string SchemaVersion => DictionaryLazyContract.DetailsV2Schema;
    public string Stage => "lexical_relations";
    public DictionarySenseDetailsRequest ToLegacy() => new(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage,
        CompletenessProfileVersion, VariantCode, ExistingData, Relations);
}
public sealed record DictionarySenseDetailsV2Data(string UsageAssessment, string? UsageNote,
    IReadOnlyList<DictionarySenseTranslationNote> TranslationNotes, IReadOnlyList<DictionaryAiRelationAssessment> Relations,
    DictionaryReferenceDefinitionAssessment ReferenceDefinition);
public record DictionarySenseDetailsV2Result(string SchemaVersion, string Stage, string Status,
    DictionarySenseDetailsV2Data? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode)
{
    public DictionarySenseDetailsResult ToLegacy() => new(DictionaryLazyContract.DetailsSchema, Stage, Status,
        Data is null ? null : new(Data.UsageAssessment, Data.UsageNote, Data.TranslationNotes, Data.Relations), CorrectionProposals, ReasonCode);
}

public static partial class DictionaryLazyContract
{
    public const string CoreV2Schema = "lexiloop-ai-verb-core-v2";
    public const string DetailsV2Schema = "lexiloop-ai-sense-details-v2";
    public const string DefinitionProfile = "reference-definition-v1";
    public static bool IsReferenceDefinition(string schema) => schema is CoreV2Schema or DetailsV2Schema or CoreV3Schema or DetailsV3Schema;
    public static bool IsCorePage(string schema) => schema is CoreSchema or CoreV2Schema or CoreV3Schema;
    public static bool IsSenseDetails(string schema) => schema is DetailsSchema or DetailsV2Schema or DetailsV3Schema;

    private static void DefinitionAssessment(DictionaryReferenceDefinitionAssessment? d, string language)
    {
        Require(d is not null && d.LanguageCode == language && d.AssessmentStatus is "assessed" or "uncertain");
        Require(d.AssessmentStatus == "assessed" ? Text(d.Text, 512) && d.ReasonCode is null
            : d.Text is null && d.ReasonCode is "insufficient_confidence" or "conflicting_evidence" or "missing_context" or "coverage_scope_unclear");
    }
    private static void DefinitionContext(DictionaryReferenceDefinitionContext? d, string language, IEnumerable<string> senses)
    {
        Require(d is null || d.LanguageCode == language && d.ContentRevision>0 && Text(d.Text,512) && senses.Contains(d.SenseRef));
    }
    private static void ValidateReferenceRequest(object value)
    {
        switch (value)
        {
            case DictionaryVerbCoreV2Request r:
                ValidateRequest(r.ToLegacy());
                Require(r.ExistingDefinitions is not null && r.ExistingDefinitions.Count <= 4096
                    && r.ExistingDefinitions.Select(d => d.SenseRef).Distinct().Count() == r.ExistingDefinitions.Count);
                foreach (var d in r.ExistingDefinitions)
                    DefinitionContext(d,r.ReferenceLanguage,r.ExistingData.SelectMany(o=>o.Senses.Select(s=>s.Reference)));
                break;
            case DictionarySenseDetailsV2Request r:
                ValidateRequest(r.ToLegacy());
                DefinitionContext(r.ExistingDefinition,r.ReferenceLanguage,[r.ExistingData.Senses.Single().Reference]);
                break;
            default: throw new DictionaryAiContractException("invalid_request");
        }
    }
    private static void ValidateReferenceResult(object request, object result)
    {
        switch (request,result)
        {
            case (DictionaryVerbCoreV2Request r,DictionaryVerbCoreV2Result v):
                Require(v.SchemaVersion==CoreV2Schema && v.CorrectionProposals is {Count:0});
                Require(v.Data is null || v.Data.Candidates is not null && v.Data.Candidates.All(c=>c is not null && c.Senses is not null && c.Senses.All(s=>s is not null)));
                ValidateResult(r.ToLegacy(),v.ToLegacy());
                foreach(var s in v.Data?.Candidates.SelectMany(c=>c.Senses) ?? [])
                {
                    DefinitionAssessment(s.ReferenceDefinition,r.ReferenceLanguage);
                    var existing=r.ExistingDefinitions.SingleOrDefault(d=>d.SenseRef==s.ExistingSenseRef);
                    Require(existing is null || s.ReferenceDefinition.AssessmentStatus=="uncertain" || s.ReferenceDefinition.Text==existing.Text);
                }
                break;
            case (DictionarySenseDetailsV2Request r,DictionarySenseDetailsV2Result v):
                Require(v.SchemaVersion==DetailsV2Schema);
                ValidateResult(r.ToLegacy(),v.ToLegacy());
                if(v.Data is not null)
                {
                    if(r.ExistingDetailsReady)
                    {
                        var current=r.ExistingData.Senses.Single();
                        Require(v.Data.UsageNote is null || v.Data.UsageNote==current.UsageNote);
                        Require(v.Data.TranslationNotes.All(n=>n.UsageNote is null || n.UsageNote==current.Translations.Single(t=>t.Reference==n.TranslationRef).UsageNote));
                        Require(v.Data.Relations.All(a=>a.Additions.Count==0));
                    }
                    DefinitionAssessment(v.Data.ReferenceDefinition,r.ReferenceLanguage);
                    Require(r.ExistingDefinition is null || v.Data.ReferenceDefinition.AssessmentStatus=="uncertain"
                        || v.Data.ReferenceDefinition.Text==r.ExistingDefinition.Text);
                }
                break;
            default: throw new DictionaryAiContractException("invalid_candidate");
        }
    }

    public static DictionaryAiStageOutcome ReadReferenceReview(DictionaryAiStageWork work,string payload,
        DictionaryCorrectionProvenance provenance,Guid captureId)
    {
        var result=Read<DictionarySenseDetailsV2Result>(payload);
        var request=(DictionarySenseDetailsV2Request)work.Request;
        ValidateRequest(request);
        Require(result.SchemaVersion==DetailsV2Schema && result.Stage=="lexical_relations");
        if(result.CorrectionProposals is {Count:>0})
        {
            var sense=request.ExistingData.Senses.Single();
            Require(result.CorrectionProposals.Where(p=>p.TargetRef==sense.Reference)
                .All(p=>p.ProposedLanguage is null || p.ProposedLanguage==sense.DefinitionLanguage));
        }
        if(result.CorrectionProposals is {Count:>0} || result.Status=="uncertain")
        {
            var legacyWork=work with { Request=request.ToLegacy(), Scope=work.Scope with {SchemaVersion=DetailsSchema} };
            var outcome=ReadReview(legacyWork,DictionaryAiCoreQualityContract.Payload(result.ToLegacy()),provenance,captureId);
            return outcome switch
            {
                DictionaryAiReviewRequired review=>new DictionaryAiReviewRequired(work,captureId,review.Suggestions,provenance),
                DictionaryAiUncertaintyReviewRequired review=>new DictionaryAiUncertaintyReviewRequired(work,captureId,review.FailureDetails,provenance),
                _=>throw new DictionaryAiContractException("invalid_candidate")
            };
        }
        ValidateResult(request,result);
        return result.Status=="completed" ? new DictionaryAiAcceptedStage(result) : new DictionaryAiRejectedStage(result.ReasonCode!);
    }
}
