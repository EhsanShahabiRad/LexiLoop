using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryCorrectionContract
{
    public const string CaptureVersion = "lexiloop-correction-capture-v1";
    public const string BaseVersion = "lexiloop-correction-base-v1";
    public const string SuggestionVersion = "lexiloop-correction-suggestion-v1";
    public const int MaximumAggregates = 1000;
    public const int MaximumRevisions = 4;
    public const int MaximumSuggestions = 64;
    public const int MaximumBaseBytes = 131072;
    public const int MaximumSuggestionBytes = 65536;

    private static readonly string[] Languages = ["de", "en"];
    private static readonly string[] Parts = ["adjective", "adverb", "interjection", "numeral",
        "pronoun", "noun", "verb", "adposition", "function_word", "phrase"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DictionaryAiComponentLimits Limits = new(4096, 64, 256, 32, 128, 8, 8, 16, 262144);
    private static readonly DictionaryAiComponentContractGuard Guard = new(Limits, Languages, Parts);
    private static readonly DictionaryAiEnrichmentContract Core = new(new(4096, 64, 8, 32, 262144), Languages, Parts);
    private static readonly DictionaryAiGrammarContract Grammar = new(Limits, Languages, Parts);
    private static readonly DictionaryAiLexicalRelationsContract Relations = new(Limits, Languages, Parts);
    private static readonly DictionaryAiPronunciationContract Pronunciation = new(Limits, 256,
        "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ", Languages, Parts);
    private static readonly DictionaryCoreCoverageContract Coverage = new();

    public void ValidateRequest(DictionaryAiStageWork work)
    {
        if (work.LexemeId is null && !IsUnpersistedCoreInventory(work) || work.LexemeId == Guid.Empty || work.Scope.Stage == "query_resolution"
            || work.Scope.LearningLanguage != "de" || work.Scope.ReferenceLanguage != "en"
            || work.Scope.CompletenessProfileVersion != "de-verb-v1")
            throw new DictionaryAiContractException("unsupported_stage");
        if (work.Request is DictionaryAiIdentityStageRequest identity)
            new DictionaryAiIdentityContract().ValidateRequest(identity);
        else
        {
            switch (work.Request)
            {
                case DictionaryAiSenseInventoryRequest request: Core.ValidateRequest(request); break;
                case DictionaryAiTranslationCompletionRequest request: Core.ValidateRequest(request); break;
                case DictionaryAiGrammarRequest request: Grammar.ValidateRequest(request); break;
                case DictionaryAiLexicalRelationsRequest request: Relations.ValidateRequest(request); break;
                case DictionaryAiPronunciationRequest request: Pronunciation.ValidateRequest(request); break;
                case DictionaryCoreCoverageRequest request: Coverage.ValidateRequest(request); break;
                default: throw new DictionaryAiContractException("unsupported_stage");
            }
        }

        var envelope = JsonSerializer.SerializeToElement(work.Request, work.Request.GetType(), Json);
        if (envelope.GetProperty("schemaVersion").GetString() != work.Scope.SchemaVersion
            || envelope.GetProperty("stage").GetString() != work.Scope.Stage
            || envelope.GetProperty("queryText").GetString() != work.Scope.QueryText
            || envelope.GetProperty("queryLanguage").GetString() != work.Scope.QueryLanguage
            || envelope.GetProperty("learningLanguage").GetString() != work.Scope.LearningLanguage
            || envelope.GetProperty("referenceLanguage").GetString() != work.Scope.ReferenceLanguage
            || envelope.GetProperty("completenessProfileVersion").GetString() != work.Scope.CompletenessProfileVersion)
            throw new DictionaryAiContractException("invalid_request");
        var context = envelope.GetProperty("existingData");
        var owner = context.TryGetProperty("lexeme", out var lexeme) ? lexeme : context;
        if (owner.GetProperty("partOfSpeechCode").GetString() != "verb"
            || owner.GetProperty("lexemeRef").GetString() != work.Scope.LexemeRef)
            throw new DictionaryAiContractException("invalid_request");
    }

    public DictionaryAiStageOutcome ReadResponse(DictionaryAiStageWork work, string payload,
        DictionaryCorrectionProvenance provenance, Guid captureId)
    {
        try
        {
            if (payload is null || Encoding.UTF8.GetByteCount(payload) > 262144)
                throw new DictionaryAiContractException("response_limit");
            object result = work.Request is DictionaryAiIdentityStageRequest identity
                ? new DictionaryAiIdentityContract().ReadReviewResponse(identity, payload)
                : work.Request switch
                {
                    DictionaryAiSenseInventoryRequest => Guard.ReadJson<DictionaryAiSenseInventoryResult>(payload),
                    DictionaryAiTranslationCompletionRequest => Guard.ReadJson<DictionaryAiTranslationCompletionResult>(payload),
                    DictionaryAiGrammarRequest => Guard.ReadJson<DictionaryAiGrammarResult>(payload),
                    DictionaryAiLexicalRelationsRequest => Guard.ReadJson<DictionaryAiLexicalRelationsResult>(payload),
                    DictionaryAiPronunciationRequest => Guard.ReadJson<DictionaryAiPronunciationResult>(payload),
                    DictionaryCoreCoverageRequest => Guard.ReadJson<DictionaryCoreCoverageResult>(payload),
                    _ => throw new DictionaryAiContractException("unsupported_stage")
                };
            return Classify(work, result, provenance, captureId);
        }
        catch (DictionaryAiContractException exception)
        {
            return new DictionaryAiRejectedStage(exception.ReasonCode);
        }
    }

    public DictionaryAiStageOutcome Classify(DictionaryAiStageWork work, object result,
        DictionaryCorrectionProvenance provenance, Guid captureId)
    {
        try
        {
            if (work.LexemeId is null && !IsUnpersistedCoreInventory(work) || work.LexemeId == Guid.Empty || captureId == Guid.Empty
                || work.Scope.LearningLanguage != "de" || work.Scope.ReferenceLanguage != "en"
                || work.Scope.CompletenessProfileVersion != "de-verb-v1")
                throw new DictionaryAiContractException("unsupported_stage");

            ValidateRequest(work);
            var request = work.Request is DictionaryAiIdentityStageRequest identity ? identity.LegacyRequest : work.Request;
            if (work.Request is DictionaryAiIdentityStageRequest identityRequest)
                new DictionaryAiIdentityContract().ValidateReviewResult(identityRequest, result);
            else ValidateReview(request, result);
            using var envelope = JsonSerializer.SerializeToDocument(result, result.GetType(), Json);
            if (envelope.RootElement.GetProperty("schemaVersion").GetString() != work.Scope.SchemaVersion
                || envelope.RootElement.GetProperty("stage").GetString() != work.Scope.Stage)
                throw new DictionaryAiContractException("invalid_response");
            if (envelope.RootElement.GetProperty("status").GetString() != "completed")
            {
                if (result is DictionaryCoreCoverageDiagnosticResult { Status: "uncertain",
                    ReasonCode: "insufficient_confidence", FailureDetails: not null } uncertain && work.LexemeId.HasValue)
                {
                    ValidateProvenance(provenance);
                    _ = DictionaryUncertaintyReviewContract.Payload(work, uncertain.FailureDetails);
                    return new DictionaryAiUncertaintyReviewRequired(work, captureId, uncertain.FailureDetails, provenance);
                }
                return new DictionaryAiRejectedStage(envelope.RootElement.GetProperty("reasonCode").GetString()
                    ?? "assessment_incomplete", (result as DictionaryCoreCoverageDiagnosticResult)?.FailureDetails);
            }

            var suggestions = Suggestions(result);
            if (suggestions.Count == 0)
            {
                if (request is DictionaryCoreCoverageRequest coverageRequest)
                {
                    if (work.Request is DictionaryAiIdentityStageRequest)
                        Coverage.ValidateResult(coverageRequest,
                            (DictionaryCoreCoverageResult)DictionaryAiIdentityContract.SemanticResult(result));
                    else Coverage.ValidateResult(coverageRequest, (DictionaryCoreCoverageResult)result);
                }
                else DictionaryAiRuntimeValidation.Validate(work, result);
                return new DictionaryAiAcceptedStage(result);
            }

            if (suggestions.Count > MaximumSuggestions)
                throw new DictionaryAiContractException("correction_capture_limit");
            ValidateProvenance(provenance);
            _ = Payload(suggestions);
            return new DictionaryAiReviewRequired(work, captureId, suggestions, provenance);
        }
        catch (DictionaryAiContractException exception)
        {
            return new DictionaryAiRejectedStage(exception.ReasonCode);
        }
    }

    public static string Payload(IReadOnlyList<DictionaryAiCorrectionProposal> suggestions)
    {
        var payload = JsonSerializer.Serialize(new
        {
            schemaVersion = SuggestionVersion,
            suggestions = suggestions.OrderBy(item => item.TargetRef, StringComparer.Ordinal)
                .ThenBy(item => item.ReasonCode, StringComparer.Ordinal)
                .ThenBy(item => item.ProposedLanguage, StringComparer.Ordinal)
                .ThenBy(item => item.ProposedText, StringComparer.Ordinal),
            evidence = Array.Empty<object>()
        }, Json);
        if (Encoding.UTF8.GetByteCount(payload) > MaximumSuggestionBytes)
            throw new DictionaryAiContractException("correction_capture_limit");
        return payload;
    }

    private static void ValidateReview(object request, object result)
    {
        switch (request, result)
        {
            case (DictionaryAiSenseInventoryRequest input, DictionaryAiSenseInventoryResult output):
                Core.ValidateResult(input, output); break;
            case (DictionaryAiTranslationCompletionRequest input, DictionaryAiTranslationCompletionResult output):
                Core.ValidateReviewResult(input, output);
                if (output.Data?.NewTranslations.Any(item => item.TargetLookup?.Forms.Count > 32
                    || item.TargetLookup?.Lemma.Length > 256) == true)
                    throw new DictionaryAiContractException("target_form_limit");
                break;
            case (DictionaryAiGrammarRequest input, DictionaryAiGrammarResult output):
                Grammar.ValidateResult(input, output); break;
            case (DictionaryAiLexicalRelationsRequest input, DictionaryAiLexicalRelationsResult output):
                Relations.ValidateResult(input, output); break;
            case (DictionaryAiPronunciationRequest input, DictionaryAiPronunciationResult output):
                Pronunciation.ValidateReviewResult(input, output); break;
            case (DictionaryCoreCoverageRequest input, DictionaryCoreCoverageResult output):
                Coverage.ValidateReviewResult(input, output); break;
            default: throw new DictionaryAiContractException("invalid_stage_result");
        }
    }

    private static bool IsUnpersistedCoreInventory(DictionaryAiStageWork work) =>
        work.LexemeId is null && work.Scope.Stage == "sense_inventory"
        && work.Scope.SchemaVersion == DictionaryAiIdentityContract.Schema("sense_inventory")
        && work.Request is DictionaryAiIdentityStageRequest { LegacyRequest: DictionaryAiSenseInventoryRequest request }
        && request.ExistingData.Senses.Count == 0;

    private static IReadOnlyList<DictionaryAiCorrectionProposal> Suggestions(object result) => result switch
    {
        DictionaryCoreCoverageDiagnosticResult value => value.CorrectionProposals,
        DictionaryAiSenseInventoryResult value => value.CorrectionProposals,
        DictionaryAiTranslationCompletionResult value => value.CorrectionProposals,
        DictionaryAiGrammarResult value => value.CorrectionProposals,
        DictionaryAiLexicalRelationsResult value => value.CorrectionProposals,
        DictionaryAiPronunciationResult value => value.CorrectionProposals,
        DictionaryCoreCoverageResult value => value.CorrectionProposals,
        _ => throw new DictionaryAiContractException("invalid_stage_result")
    };

    private static void ValidateProvenance(DictionaryCorrectionProvenance provenance)
    {
        static bool Identifier(string value, bool model = false, bool provider = false) =>
            value is not null && Regex.IsMatch(value, model
                ? "\\A[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}\\z"
                : provider ? "\\A[A-Za-z][A-Za-z0-9_.-]{0,63}\\z"
                : "\\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\\z", RegexOptions.CultureInvariant);
        if (provenance is null || !Identifier(provenance.ProviderId, provider: true)
            || !Identifier(provenance.ConfiguredModel, model: true)
            || provenance.ReturnedModel is not null && !Identifier(provenance.ReturnedModel, model: true)
            || !Identifier(provenance.PromptVersion) || !Identifier(provenance.LimitsVersion))
            throw new DictionaryAiContractException("invalid_provenance");
    }
}
