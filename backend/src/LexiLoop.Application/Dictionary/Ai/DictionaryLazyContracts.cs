using System.Text;
using System.Text.Json;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryVerbCoreRequest(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion,
    string PageReference, int PageNumber, IReadOnlyList<DictionaryVerbCoreContext> ExistingData)
{
    public string SchemaVersion => DictionaryLazyContract.CoreSchema;
    public string Stage => "query_resolution";
}
public sealed record DictionaryVerbCoreContext(string Reference, string Lemma, string VariantCode,
    IReadOnlyList<DictionaryAiSenseContext> Senses);
public sealed record DictionaryVerbCoreTranslation(string TranslationText, string? UsageNote, string? RegisterLabel,
    DictionaryAiTargetLookup? TargetLookup);
public sealed record DictionaryVerbCoreSense(string Reference, string? ExistingSenseRef, string DefinitionText,
    string? UsageNote, string? RegisterLabel, string? DomainLabel, IReadOnlyList<DictionaryVerbCoreTranslation> Translations);
public sealed record DictionaryVerbCoreCandidate(string Reference, string? ExistingLexemeRef, string Lemma,
    string PartOfSpeechCode, string EntryKind, string VariantCode, string MatchType,
    DictionaryAiAtomicForm? MatchedForm, IReadOnlyList<DictionaryVerbCoreSense> Senses);
public sealed record DictionaryVerbCoreData(string InputKind, IReadOnlyList<DictionaryVerbCoreCandidate> Candidates,
    string Continuation);
public sealed record DictionaryVerbCoreResult(string SchemaVersion, string Stage, string Status,
    DictionaryVerbCoreData? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode);

public sealed record DictionarySenseDetailsRequest(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion,
    string VariantCode, DictionaryAiEnrichmentContext ExistingData, IReadOnlyList<DictionaryAiExistingRelation> Relations)
{
    public string SchemaVersion => DictionaryLazyContract.DetailsSchema;
    public string Stage => "lexical_relations";
}
public sealed record DictionarySenseTranslationNote(string TranslationRef, string AssessmentStatus, string? UsageNote);
public sealed record DictionarySenseDetailsData(string UsageAssessment, string? UsageNote,
    IReadOnlyList<DictionarySenseTranslationNote> TranslationNotes, IReadOnlyList<DictionaryAiRelationAssessment> Relations);
public sealed record DictionarySenseDetailsResult(string SchemaVersion, string Stage, string Status,
    DictionarySenseDetailsData? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record DictionaryGrammarSelector(string Section, string? Mood = null, string? Tense = null,
    string? Person = null, string? Number = null)
{
    public string RequestKey => Section == "active_slot" ? $"active_slot:{Mood}:{Tense}:{Person}:{Number ?? "none"}" : Section;
}
public sealed record DictionaryVerbGrammarSectionRequest(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion,
    string VariantCode, DictionaryGrammarSelector Selector, DictionaryAiGrammarContext ExistingData)
{
    public string SchemaVersion => DictionaryLazyContract.GrammarSchema;
    public string Stage => "grammar_morphology";
}
public sealed record DictionaryVerbGrammarSectionResult(string SchemaVersion, string Stage, string Status,
    DictionaryAiGrammarData? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record DictionaryDetailsRequest(Guid WordLexemeId, Guid? WordSenseId, string ReferenceLanguage,
    string Component, DictionaryGrammarSelector? Selector = null);
public sealed record DictionaryDetailsResult(string Status, Guid WordLexemeId, Guid? WordSenseId, string Component,
    DictionaryResolutionMatchDto? Match, Guid? RequestId = null, string? ReasonCode = null)
{
    public DictionaryAiGrammarProfile? GrammarSection { get; init; }
}
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record DictionaryCoreContinuationRequest(Guid OperationId, long MembershipRevision, int PageNumber);
public sealed record DictionaryCorePageDto(Guid OperationId, long MembershipRevision, int NextPageNumber,
    bool HasMore, string CoverageStatus, string? ReasonCode = null)
{
    public static DictionaryCorePageDto? From(DictionaryQueryProgress? p) => p?.NextPageNumber is > 0 and <= 17
        ? new(p.OperationId, p.ResultRevision, p.NextPageNumber,
            p.DiscoveryState == "pending" && p.SafeReasonCode is null && !p.IsCorePending && p.NextPageNumber <= 16,
            p.IsCorePending ? "pending" : p.DiscoveryState == "limited" ? "limited" : "partial", p.SafeReasonCode) : null;
}

public interface IDictionaryLazyProvider
{
    Task<object> ExecuteLazyAsync(DictionaryAiStageWork work, CancellationToken token);
}
public interface IDictionaryDetailsService
{
    Task<DictionaryDetailsResult> RequestDetailsAsync(DictionaryDetailsRequest request, CancellationToken token);
    Task<DictionaryDetailsResult> ReadDetailsAsync(Guid requestId, CancellationToken token);
    Task<DictionaryQueryStartResult> ContinueCoreAsync(DictionaryCoreContinuationRequest request, CancellationToken token);
}

public static partial class DictionaryLazyContract
{
    public const string CoreSchema = "lexiloop-ai-verb-core-v1";
    public const string DetailsSchema = "lexiloop-ai-sense-details-v1";
    public const string GrammarSchema = "lexiloop-ai-verb-grammar-section-v1";
    public const int MaximumBytes = 32768;
    private static readonly DictionaryAiComponentContractGuard Guard = new(
        new(1024, 64, 256, 32, 128, 8, 8, 8, MaximumBytes), ["de", "en"], ["verb"]);
    public static bool IsLazy(string schema) => schema is ResolutionSchema or CoreSchema or DetailsSchema or GrammarSchema or CoreV2Schema or DetailsV2Schema or CoreV3Schema or DetailsV3Schema;
    public static T Read<T>(string text) where T : class => Guard.ReadJson<T>(text);
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string code = "invalid_candidate",
        [System.Runtime.CompilerServices.CallerMemberName] string? rule = null)
    { if (!condition) throw new DictionaryAiContractException(code, rule); }
    private static bool Text(string? text, int limit) => text is { Length: > 0 } && text.Length <= limit
        && text == text.Trim() && !text.Any(char.IsControl) && text.IsNormalized(NormalizationForm.FormC);
    private static bool Optional(string? text, int limit) => text is null || Text(text, limit);
    private static bool Ref(string? text) => DictionaryAiComponentContractGuard.IsReference(text);
    private static void Bounded(object value) =>
        Require(Encoding.UTF8.GetByteCount(DictionaryAiCoreQualityContract.Payload(value)) <= MaximumBytes, "context_limit");

    private static void ValidateHint(string variant)
    {
        if (variant != "unspecified") new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, variant).Validate();
    }

    public static void ValidateRequest(object request)
    {
        Bounded(request);
        if (request is DictionaryVerbCoreV3Request or DictionarySenseDetailsV3Request) { ValidateTranslationRequest(request); return; }
        if (request is DictionaryVerbCoreV2Request or DictionarySenseDetailsV2Request) { ValidateReferenceRequest(request); return; }
        switch (request)
        {
            case DictionaryVerbResolutionRequest r:
                Roles(r.QueryText, r.QueryLanguage, r.LearningLanguage, r.ReferenceLanguage, r.CompletenessProfileVersion);
                Require(r.QueryLanguage == "de", "unsupported_profile");
                break;
            case DictionaryVerbCoreRequest r:
                Roles(r.QueryText, r.QueryLanguage, r.LearningLanguage, r.ReferenceLanguage, r.CompletenessProfileVersion);
                Require(r.PageNumber is >= 1 and <= 16 && r.PageReference == "page_" + r.PageNumber
                    && r.ExistingData is not null && r.ExistingData.Count <= 64, "invalid_request");
                var refs = new HashSet<string>(StringComparer.Ordinal);
                foreach (var owner in r.ExistingData)
                {
                    Require(owner is not null && Ref(owner.Reference) && refs.Add(owner.Reference)
                        && Text(owner.Lemma, 256) && owner.Senses is not null && owner.Senses.Count <= 64);
                    ValidateHint(owner.VariantCode);
                    foreach (var sense in owner.Senses)
                    {
                        Require(sense is not null && Ref(sense.Reference) && refs.Add(sense.Reference)
                            && Optional(sense.DefinitionText, 256) && sense.Translations is not null && sense.Translations.Count <= 8);
                        foreach (var t in sense.Translations)
                            Require(t is not null && Ref(t.Reference) && refs.Add(t.Reference)
                                && Text(t.TranslationText, 256) && t.TranslationLanguage == "en");
                    }
                }
                break;
            case DictionarySenseDetailsRequest r:
                Roles(r.QueryText, r.QueryLanguage, r.LearningLanguage, r.ReferenceLanguage, r.CompletenessProfileVersion);
                Require(r.ExistingData is not null && r.ExistingData.PartOfSpeechCode == "verb"
                    && r.ExistingData.Senses is { Count: 1 } && r.ExistingData.Senses[0].Translations is { Count: <= 8 }
                    && r.Relations is not null && r.Relations.Count <= 16, "invalid_request");
                ValidateHint(r.VariantCode);
                var senseContext = r.ExistingData.Senses[0];
                Require(Ref(r.ExistingData.LexemeRef) && Text(r.ExistingData.Lemma, 256) && Ref(senseContext.Reference));
                foreach (var t in senseContext.Translations) Require(Ref(t.Reference) && t.TranslationLanguage == "en" && Text(t.TranslationText, 256));
                Require(senseContext.Translations.Select(t => t.Reference).Distinct().Count() == senseContext.Translations.Count);
                Require(r.Relations.All(t => t.SenseRef == senseContext.Reference));
                break;
            case DictionaryVerbGrammarSectionRequest r:
                Roles(r.QueryText, r.QueryLanguage, r.LearningLanguage, r.ReferenceLanguage, r.CompletenessProfileVersion);
                ValidateSelector(r.Selector);
                Require(r.ExistingData?.Lexeme.PartOfSpeechCode == "verb"
                    && r.ExistingData.Lexeme.Senses.Count == (r.Selector.Section == "sense_valency" ? 1 : 0));
                ValidateHint(r.VariantCode);
                break;
            default: throw new DictionaryAiContractException("invalid_request");
        }
    }
    private static void Roles(string query, string queryLanguage, string learning, string reference, string profile) =>
        Require(Text(query, 256) && queryLanguage is "de" or "en" && learning == "de" && reference == "en"
            && profile == "de-verb-v1", "unsupported_profile");
    public static void ValidateSelector(DictionaryGrammarSelector? s)
    {
        Require(s is not null && s.Section is "classification" or "principal_parts" or "active_slot" or "sense_valency", "invalid_input");
        if (s!.Section == "active_slot")
            Require(DictionaryAiGrammarContract.IsSupportedSlot(s.Mood, s.Tense, s.Person, s.Number), "invalid_input");
        else Require(s.Mood is null && s.Tense is null && s.Person is null && s.Number is null, "invalid_input");
    }
    public static void ValidateResult(object request, object result)
    {
        ValidateRequest(request); Bounded(result);
        if (request is DictionaryVerbCoreV3Request or DictionarySenseDetailsV3Request) { ValidateTranslationResult(request,result); return; }
        if (request is DictionaryVerbCoreV2Request or DictionarySenseDetailsV2Request) { ValidateReferenceResult(request,result); return; }
        var envelope = JsonSerializer.SerializeToElement(result, result.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var schema = envelope.GetProperty("schemaVersion").GetString();
        var stage = envelope.GetProperty("stage").GetString();
        Require((request, schema, stage) is (DictionaryVerbResolutionRequest, ResolutionSchema, "query_resolution")
            or (DictionaryVerbCoreRequest, CoreSchema, "query_resolution")
            or (DictionarySenseDetailsRequest, DetailsSchema, "lexical_relations")
            or (DictionaryVerbGrammarSectionRequest, GrammarSchema, "grammar_morphology"));
        var status = envelope.GetProperty("status").GetString();
        var corrections = envelope.GetProperty("correctionProposals");
        Require(corrections.ValueKind == JsonValueKind.Array && corrections.GetArrayLength() <= 64);
        if (status != "completed")
        {
            var reason = status switch { "uncertain" => "insufficient_confidence", "refused" => "provider_refusal",
                "not_found" => "not_found", "invalid_input" => "invalid_input", _ => null };
            Require(reason is not null && envelope.GetProperty("reasonCode").GetString() == reason
                && envelope.GetProperty("data").ValueKind == JsonValueKind.Null && corrections.GetArrayLength() == 0);
            return;
        }
        Require(envelope.GetProperty("reasonCode").ValueKind == JsonValueKind.Null);
        switch (request, result)
        {
            case (DictionaryVerbResolutionRequest r, DictionaryVerbResolutionResult v): ValidateResolution(r, v.Data!); break;
            case (DictionaryVerbCoreRequest r, DictionaryVerbCoreResult v): ValidateCore(r, v.Data!); break;
            case (DictionarySenseDetailsRequest r, DictionarySenseDetailsResult v): ValidateDetails(r, v.Data!); break;
            case (DictionaryVerbGrammarSectionRequest r, DictionaryVerbGrammarSectionResult v): ValidateGrammar(r, v.Data!); break;
            default: throw new DictionaryAiContractException("invalid_candidate");
        }
    }
    private static void ValidateCore(DictionaryVerbCoreRequest r, DictionaryVerbCoreData data)
    {
        Require(data is not null && data.InputKind is "word" or "phrase_or_expression"
            && data.Continuation is "more" or "exhausted" && data.Candidates is not null
            && data.Candidates.Count <= 4 && (data.Candidates.Count != 0 || data.Continuation == "exhausted"));
        var refs = r.ExistingData.Select(o => o.Reference).Concat(r.ExistingData.SelectMany(o =>
            o.Senses.Select(s => s.Reference).Concat(o.Senses.SelectMany(s => s.Translations.Select(t => t.Reference)))))
            .ToHashSet(StringComparer.Ordinal);
        var owners = new HashSet<string>(StringComparer.Ordinal); var count = 0;
        foreach (var c in data.Candidates)
        {
            Require(c is not null && Ref(c.Reference) && refs.Add(c.Reference) && Text(c.Lemma, 256)
                && c.PartOfSpeechCode == "verb" && c.EntryKind is "word" or "phrase" or "expression"
                && owners.Add(c.Lemma + ":" + c.EntryKind + ":" + c.VariantCode)
                && c.Senses is { Count: > 0 });
            new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, c.VariantCode).Validate();
            var existing = c.ExistingLexemeRef is null ? null : r.ExistingData.SingleOrDefault(x => x.Reference == c.ExistingLexemeRef);
            Require(c.ExistingLexemeRef is null || existing is not null && existing.Lemma == c.Lemma && (existing.VariantCode == "unspecified" || existing.VariantCode == c.VariantCode));
            Require(r.QueryLanguage == "en" ? c.MatchType == "reference_translation" && c.MatchedForm is null
                : c.MatchType == "headword" ? Word.NormalizeSearch(c.Lemma) == Word.NormalizeSearch(r.QueryText) && c.MatchedForm is null
                : c.MatchType == "inflected_form" && c.MatchedForm is not null && c.MatchedForm.FormText == r.QueryText);
            if(c.MatchedForm is not null)
                new DictionaryAiGrammarContract(new(1024,1,1,32,1,1,1,1,MaximumBytes),["de","en"],["verb"])
                    .ValidateReviewedForm(c.MatchedForm);
            foreach (var s in c.Senses)
            {
                Require(s is not null && ++count <= 8 && Ref(s.Reference) && refs.Add(s.Reference)
                    && Text(s.DefinitionText, 256) && Optional(s.UsageNote, 512)
                    && Optional(s.RegisterLabel, 256) && Optional(s.DomainLabel, 256) && s.Translations is { Count: >= 1 and <= 4 });
                var old = s.ExistingSenseRef is null ? null : existing?.Senses.SingleOrDefault(x => x.Reference == s.ExistingSenseRef);
                Require(s.ExistingSenseRef is null || old is not null && old.DefinitionText == s.DefinitionText);
                var texts = new HashSet<string>(StringComparer.Ordinal);
                foreach (var t in s.Translations)
                    Require(t is not null && Text(t.TranslationText, 256) && texts.Add(t.TranslationText)
                        && Optional(t.UsageNote, 512) && Optional(t.RegisterLabel, 256)
                        && (t.TargetLookup is null || Text(t.TargetLookup.Lemma, 256)
                            && t.TargetLookup.PartOfSpeechCode is null && t.TargetLookup.EntryKind is null
                            && t.TargetLookup.Forms is { Count: <= 8 }
                            && t.TargetLookup.Forms.All(f => Text(f.FormText,256)&&Text(f.FormType,64))));
            }
        }
    }
    public static DictionaryAiStageOutcome ReadReview(DictionaryAiStageWork work, string payload,
        DictionaryCorrectionProvenance provenance, Guid captureId)
    {
        object result = work.Request switch
        {
            DictionarySenseDetailsRequest => Read<DictionarySenseDetailsResult>(payload),
            DictionaryVerbGrammarSectionRequest => Read<DictionaryVerbGrammarSectionResult>(payload),
            _ => throw new DictionaryAiContractException("unsupported_stage")
        };
        ValidateRequest(work.Request); Bounded(result);
        var envelope = JsonSerializer.SerializeToElement(result, result.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Require(envelope.GetProperty("schemaVersion").GetString() == work.Scope.SchemaVersion
            && envelope.GetProperty("stage").GetString() == work.Scope.Stage && work.LexemeId.HasValue);
        var suggestions = result is DictionarySenseDetailsResult details ? details.CorrectionProposals
            : ((DictionaryVerbGrammarSectionResult)result).CorrectionProposals;
        if (suggestions is { Count: > 0 })
        {
            Require(envelope.GetProperty("status").GetString() == "completed" && envelope.GetProperty("reasonCode").ValueKind == JsonValueKind.Null);
            var context = JsonSerializer.SerializeToElement(work.Request, work.Request.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("existingData");
            var refs = new HashSet<string>(StringComparer.Ordinal);
            void Collect(JsonElement value) {
                if (value.ValueKind == JsonValueKind.Object) foreach (var p in value.EnumerateObject()) {
                    if (p.Name is "reference" or "lexemeRef" && p.Value.ValueKind == JsonValueKind.String) refs.Add(p.Value.GetString()!);
                    Collect(p.Value);
                }
                else if (value.ValueKind == JsonValueKind.Array) foreach (var v in value.EnumerateArray()) Collect(v);
            }
            Collect(context);
            var targets = new HashSet<string>(StringComparer.Ordinal);
            Require(suggestions.Count <= 64 && suggestions.All(p => p is not null && refs.Contains(p.TargetRef)
                && targets.Add(p.TargetRef) && p.ReasonCode is "meaning_mismatch" or "grammar_mismatch" or "suspected_duplicate" or "uncertain_content"
                && Optional(p.ProposedText,1024) && (p.ProposedText is null) == (p.ProposedLanguage is null)
                && (p.ProposedLanguage is null or "de" or "en")));
            return new DictionaryAiReviewRequired(work,captureId,suggestions,provenance);
        }
        ValidateResult(work.Request,result);
        if (envelope.GetProperty("status").GetString() == "uncertain")
        {
            var reference = work.Request is DictionarySenseDetailsRequest input
                ? input.ExistingData.Senses.Single().Reference : work.Scope.LexemeRef!;
            return new DictionaryAiUncertaintyReviewRequired(work,captureId,
                new("coverage_scope_unclear",[reference],[],"The provider returned insufficient_confidence without additional diagnostics for the selected request."),provenance);
        }
        if (envelope.GetProperty("status").GetString() != "completed")
            return new DictionaryAiRejectedStage(envelope.GetProperty("reasonCode").GetString()!);
        if(work.Request is DictionaryVerbGrammarSectionRequest grammarRequest && result is DictionaryVerbGrammarSectionResult {Data:not null} grammarResult)
        {
            var incoming=grammarResult.Data.Additions;
            var conflicting=grammarRequest.ExistingData.GrammarProfiles.FirstOrDefault(p=>
                incoming.Classification.Any(n=>p.Data.Classification.Any(o=>o.Key==n.Key&&o.AssessmentStatus!="unknown"))
                ||incoming.PrincipalParts.Any(n=>p.Data.PrincipalParts.Any(o=>o.Key==n.Key&&o.AssessmentStatus!="unknown"))
                ||incoming.ActiveParadigms.Any(n=>p.Data.ActiveParadigms.Any(o=>o.Mood==n.Mood&&o.Tense==n.Tense&&o.Person==n.Person&&o.Number==n.Number&&o.AssessmentStatus!="unknown"))
                ||incoming.SenseValency.Any(n=>p.Data.SenseValency.Any(o=>o.SenseRef==n.SenseRef&&o.AssessmentStatus!="unknown")));
            if(conflicting is not null)
                return new DictionaryAiUncertaintyReviewRequired(work,captureId,new("conflicting_evidence",[conflicting.Reference],[],
                    "Generated grammar attempts to repeat or replace an existing assessed field; manual review is required."),provenance);
        }
        return new DictionaryAiAcceptedStage(result);
    }

    private static void ValidateDetails(DictionarySenseDetailsRequest r, DictionarySenseDetailsData data)
    {
        DetailsRule(data is not null && data.UsageAssessment is "assessed" or "uncertain", "details_usage_assessment");
        DetailsRule(Optional(data.UsageNote, 1024) && data.TranslationNotes is not null && data.Relations is { Count: 2 }, "details_shape");
        var sense = r.ExistingData.Senses.Single();
        DetailsRule(data.UsageAssessment == "assessed" || data.UsageNote is null, "details_uncertain_usage");
        DetailsRule(sense.UsageNote is null || data.UsageNote is null || data.UsageNote == sense.UsageNote, "details_existing_usage");
        var translations = sense.Translations.ToDictionary(t => t.Reference);
        DetailsRule(data.TranslationNotes.Count == translations.Count, "details_translation_count");
        foreach (var note in data.TranslationNotes)
        {
            DetailsRule(note is not null && translations.Remove(note.TranslationRef), "details_translation_ref");
            DetailsRule(note.AssessmentStatus is "assessed" or "uncertain" && Optional(note.UsageNote, 1024)
                && (note.AssessmentStatus == "assessed" || note.UsageNote is null), "details_translation_assessment");
            var original = sense.Translations.Single(t => t.Reference == note.TranslationRef).UsageNote;
            DetailsRule(original is null || note.UsageNote is null || original == note.UsageNote, "details_existing_translation_usage");
        }
        var component = new DictionaryAiComponentContext(r.ExistingData.LexemeRef, r.ExistingData.Lemma,
            "verb", r.ExistingData.EntryKind, [new(sense.Reference, sense.DefinitionText, sense.DefinitionLanguage,
                sense.UsageNote, sense.RegisterLabel, sense.DomainLabel)]);
        try
        {
            new DictionaryAiLexicalRelationsContract(new(1024, 1, 1, 1, 1, 8, 8, 8, MaximumBytes), ["de", "en"], ["verb"])
                .ValidateResult(new(r.QueryText,r.QueryLanguage,"de","en","de-verb-v1",new(component,r.Relations)),
                    new(DictionaryAiLexicalRelationsContract.SchemaVersion,"lexical_relations","completed",new(data.Relations),[],null));
        }
        catch (DictionaryAiContractException exception)
        { throw new DictionaryAiContractException(exception.ReasonCode, "details_relation_contract"); }
    }
    private static void DetailsRule([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid, string rule)
    {
        if (!valid) throw new DictionaryAiContractException("invalid_candidate", rule);
    }
    private static void ValidateGrammar(DictionaryVerbGrammarSectionRequest r, DictionaryAiGrammarData data)
    {
        Require(data?.Additions is not null && data.AtomicForms is not null && data.AtomicForms.Count <= 8
            && data.AcceptedFormRefs is not null && data.AcceptedGrammarProfileRefs is not null);
        new DictionaryAiGrammarContract(new(1024, 1, 256, 32, 128, 8, 8, 8, MaximumBytes), ["de", "en"], ["verb"])
            .ValidateSectionData(r.ExistingData, data);
        var p=data.Additions;
        Require(p.Classification is not null && p.PrincipalParts is not null && p.ActiveParadigms is not null && p.SenseValency is not null);
        Require((r.Selector.Section=="classification" || p.Classification.Count==0)
            && (r.Selector.Section=="principal_parts" || p.PrincipalParts.Count==0)
            && (r.Selector.Section=="active_slot" || p.ActiveParadigms.Count==0)
            && (r.Selector.Section=="sense_valency" || p.SenseValency.Count==0));
        Require(p.Classification.Count<=8 && p.PrincipalParts.Count<=8 && p.ActiveParadigms.Count<=1 && p.SenseValency.Count<=1);
        Require(data.AcceptedFormRefs.Distinct().Count()==data.AcceptedFormRefs.Count
            && data.AcceptedFormRefs.All(x=>r.ExistingData.Forms.Any(f=>f.Reference==x)));
        Require(data.AcceptedGrammarProfileRefs.Distinct().Count()==data.AcceptedGrammarProfileRefs.Count
            && data.AcceptedGrammarProfileRefs.All(x=>r.ExistingData.GrammarProfiles.Any(f=>f.Reference==x)));
        foreach(var slot in p.ActiveParadigms) Require(slot.Mood==r.Selector.Mood&&slot.Tense==r.Selector.Tense
            &&slot.Person==r.Selector.Person&&slot.Number==r.Selector.Number&&slot.Forms.Count<=8);
        foreach(var valency in p.SenseValency) Require(valency.SenseRef==r.ExistingData.Lexeme.Senses.Single().Reference);
        Require(r.Selector.Section is "principal_parts" or "active_slot" || data.AtomicForms.Count==0);
        if (r.Selector.Section == "principal_parts")
        {
            var principal = new DictionaryAiGrammarProfile([],p.PrincipalParts.Concat(r.ExistingData.GrammarProfiles
                .SelectMany(g => g.Data.PrincipalParts)).ToArray(),[],[]);
            var allowed = DictionaryVerbPrincipalForms.From(principal,r.QueryText);
            Require(data.AtomicForms.All(f => allowed.Contains(f)));
        }
        foreach(var form in data.AtomicForms) Require(Text(form.FormText,256)&&form.FormType is not null
            &&(r.Selector.Section!="active_slot"||form.Mood==r.Selector.Mood&&form.Tense==r.Selector.Tense
                &&form.Person==r.Selector.Person&&form.Number==r.Selector.Number));
    }
}
