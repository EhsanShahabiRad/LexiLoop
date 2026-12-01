using System.Text;
using System.Text.Json;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiIdentityContract
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Languages = ["de", "en"];
    private static readonly string[] Parts = ["adjective", "adverb", "interjection", "numeral",
        "pronoun", "noun", "verb", "adposition", "function_word", "phrase"];
    private static readonly DictionaryAiComponentLimits Limits = new(4096, 64, 256, 32, 128, 8, 8, 16, 262144);
    private static readonly DictionaryAiComponentContractGuard Guard = new(Limits, Languages, Parts);
    private static readonly DictionaryAiQueryResolutionContract Query = new(new(256, 256, 16, 32768), Languages, Parts);
    private static readonly DictionaryAiEnrichmentContract Core = new(new(4096, 64, 8, 256, 262144), Languages, Parts);
    private static readonly DictionaryAiGrammarContract Grammar = new(Limits, Languages, Parts);
    private static readonly DictionaryAiLexicalRelationsContract Relations = new(Limits, Languages, Parts);
    private static readonly DictionaryAiPronunciationContract Pronunciation = new(Limits, 256,
        "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ", Languages, Parts);
    private static readonly DictionaryCoreCoverageContract Coverage = new();

    public const string PromptVersion = "lexiloop-openai-dictionary-prompt-v2";
    public const string LimitsVersion = "lexiloop-ai-pilot-v2";
    public const string CoverageSchema = "lexiloop-ai-core-coverage-v2";
    public const string CoveragePrompt = "lexiloop-openai-core-coverage-prompt-v2";
    public const string CoverageLimits = "lexiloop-ai-core-coverage-limits-v2";

    public static string Schema(string stage, bool coverage = false) => coverage && stage == "sense_inventory"
        ? CoverageSchema : stage switch
        {
            "query_resolution" => "lexiloop-ai-query-resolution-v2",
            "sense_inventory" => "lexiloop-ai-sense-inventory-v2",
            "translation_completion" => "lexiloop-ai-translation-completion-v2",
            "grammar_morphology" => "lexiloop-ai-grammar-morphology-v2",
            "lexical_relations" => "lexiloop-ai-lexical-relations-v2",
            "pronunciation" => "lexiloop-ai-pronunciation-v2",
            _ => throw Reject("unsupported_stage")
        };

    public static bool IsIdentity(string schema) => schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion || schema == CoverageSchema
        || new[] { "query_resolution", "sense_inventory", "translation_completion",
            "grammar_morphology", "lexical_relations", "pronunciation" }.Any(stage => Schema(stage) == schema);

    public void ValidateRequest(DictionaryAiIdentityQueryRequest request)
    {
        if (request is null || request.ExistingData is null)
        {
            throw Reject("invalid_request");
        }

        Query.ValidateRequest(Legacy(request));
        RequirePilot(request.LearningLanguage, request.ReferenceLanguage, request.CompletenessProfileVersion);
        foreach (var owner in request.ExistingData)
        {
            owner.LexicalIdentity?.Validate();
            if (owner.PartOfSpeechCode != "verb" && owner.LexicalIdentity is not null)
            {
                throw Reject("unsupported_identity");
            }
        }
    }

    public DictionaryAiIdentityQueryResult ReadResponse(DictionaryAiIdentityQueryRequest request, string json)
    {
        if (json is null || json.Length > 32768)
        {
            throw Reject("response_limit");
        }

        var result = Guard.ReadJson<DictionaryAiIdentityQueryResult>(json);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateResult(DictionaryAiIdentityQueryRequest request, DictionaryAiIdentityQueryResult result)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != request.SchemaVersion || result.Stage != request.Stage
            || result.CorrectionProposals is null || result.Data?.Candidates is null && result.Status == "completed"
            || result.Data?.Candidates.Count > 16)
        {
            throw Reject("invalid_response");
        }

        var candidates = result.Data?.Candidates ?? [];
        if (result.Status != "completed")
        {
            Query.ValidateResult(Legacy(request), new(DictionaryAiQueryResolutionContract.SchemaVersion,
                result.Stage, result.Status, result.Data is null ? null : new(result.Data.InputKind, []),
                result.CorrectionProposals, result.ReasonCode));
            if (candidates.Count != 0)
            {
                throw Reject("invalid_response");
            }
            return;
        }

        if (candidates.Count == 0 || result.ReasonCode is not null || result.CorrectionProposals.Count != 0)
        {
            throw Reject("invalid_response");
        }

        var references = new HashSet<string>(StringComparer.Ordinal);
        var owners = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            if (candidate is null || !DictionaryAiComponentContractGuard.IsReference(candidate.CandidateRef)
                || !references.Add(candidate.CandidateRef))
            {
                throw Reject("invalid_references");
            }

            Query.ValidateResult(Legacy(request), new(DictionaryAiQueryResolutionContract.SchemaVersion,
                result.Stage, result.Status, new(result.Data!.InputKind,
                    [new(candidate.Lemma, candidate.PartOfSpeechCode, candidate.EntryKind,
                        candidate.MatchType, candidate.MatchedText)]), [], null));
            if (candidate.PartOfSpeechCode == "verb")
            {
                (candidate.LexicalIdentity ?? throw Reject("unsupported_identity")).Validate();
            }
            else if (candidate.LexicalIdentity is not null)
            {
                throw Reject("unsupported_identity");
            }

            var siblings = request.ExistingData.Where(owner => owner.Lemma.Normalize(NormalizationForm.FormC)
                == candidate.Lemma.Normalize(NormalizationForm.FormC)
                && owner.PartOfSpeechCode == candidate.PartOfSpeechCode && owner.EntryKind == candidate.EntryKind).ToArray();
            var compatible = siblings.Where(owner => owner.LexicalIdentity == candidate.LexicalIdentity).ToArray();
            if (candidate.ExistingLexemeRef is not null)
            {
                var owner = request.ExistingData.SingleOrDefault(item => item.Reference == candidate.ExistingLexemeRef);
if (owner is null || !siblings.Contains(owner)
                    || owner.LexicalIdentity != candidate.LexicalIdentity || compatible.Length != 1)
                {
                    throw Reject("invalid_references");
                }
            }
            else if (siblings.Any(owner => owner.LexicalIdentity is null) || compatible.Length > 0)
            {
                throw Reject("ambiguous_canonical_identity");
            }

            var key = candidate.ExistingLexemeRef is not null ? "known:" + candidate.ExistingLexemeRef
                : JsonSerializer.Serialize(new { Lemma = candidate.Lemma.Normalize(NormalizationForm.FormC),
                    candidate.PartOfSpeechCode, candidate.EntryKind, candidate.LexicalIdentity }, Json);
            if (!owners.Add(key))
            {
                throw Reject("duplicate_candidate");
            }
        }
    }

    public void ValidateRequest(DictionaryAiIdentityStageRequest request)
    {
        if (request?.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
        {
            new DictionaryCoreCoverageDiagnosticsContract().ValidateRequest(request);
            return;
        }
        if (request is null || request.LexicalIdentity is null || request.LegacyRequest is null
            || request.ExistingData.ValueKind != JsonValueKind.Object)
        {
            throw Reject("invalid_request");
        }

        request.LexicalIdentity.Validate();
        RequirePilot(request.LearningLanguage, request.ReferenceLanguage, request.CompletenessProfileVersion);
        var expected = DictionaryAiIdentityStageRequest.Create(request.LegacyRequest, request.LexicalIdentity);
        if (request.SchemaVersion != expected.SchemaVersion || request.Stage != expected.Stage
            || request.QueryText != expected.QueryText || request.QueryLanguage != expected.QueryLanguage
            || request.LearningLanguage != expected.LearningLanguage || request.ReferenceLanguage != expected.ReferenceLanguage
            || request.CompletenessProfileVersion != expected.CompletenessProfileVersion
            || request.ExistingData.GetRawText() != expected.ExistingData.GetRawText()
            || !DictionaryAiComponentContractGuard.IsReference(request.LexemeRef))
        {
            throw Reject("invalid_request");
        }

        var owner = request.Stage is "grammar_morphology" or "lexical_relations" or "pronunciation"
            ? request.ExistingData.GetProperty("lexeme") : request.ExistingData;
        if (owner.GetProperty("partOfSpeechCode").GetString() != "verb"
            || owner.GetProperty("lemma").GetString() is not { Length: > 0 and <= 256 }
            || request.QueryText is not { Length: > 0 and <= 256 })
            throw Reject("unsupported_profile");

        switch (request.LegacyRequest)
        {
            case DictionaryAiSenseInventoryRequest value: Core.ValidateRequest(value); break;
            case DictionaryAiTranslationCompletionRequest value: Core.ValidateRequest(value); break;
            case DictionaryAiGrammarRequest value: Grammar.ValidateRequest(value); break;
            case DictionaryAiLexicalRelationsRequest value: Relations.ValidateRequest(value); break;
            case DictionaryAiPronunciationRequest value: Pronunciation.ValidateRequest(value); break;
            case DictionaryCoreCoverageRequest value: Coverage.ValidateRequest(value); break;
            default: throw Reject("invalid_request");
        }
    }

    public object ReadResponse(DictionaryAiIdentityStageRequest request, string json) =>
        ReadStageResponse(request, json, false);

    public object ReadReviewResponse(DictionaryAiIdentityStageRequest request, string json) =>
        ReadStageResponse(request, json, true);

    private object ReadStageResponse(DictionaryAiIdentityStageRequest request, string json, bool reviewOnly)
    {
        if (request.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
            return new DictionaryCoreCoverageDiagnosticsContract().ReadResponse(request, json, reviewOnly);
        object result = request.LegacyRequest switch
        {
            DictionaryAiSenseInventoryRequest => Guard.ReadJson<DictionaryAiSenseInventoryResult>(json),
            DictionaryAiTranslationCompletionRequest => Guard.ReadJson<DictionaryAiTranslationCompletionResult>(json),
            DictionaryAiGrammarRequest => Guard.ReadJson<DictionaryAiGrammarResult>(json),
            DictionaryAiLexicalRelationsRequest => Guard.ReadJson<DictionaryAiLexicalRelationsResult>(json),
            DictionaryAiPronunciationRequest => Guard.ReadJson<DictionaryAiPronunciationResult>(json),
            DictionaryCoreCoverageRequest => Guard.ReadJson<DictionaryCoreCoverageResult>(json),
            _ => throw Reject("invalid_request")
        };
        ValidateStageResult(request, result, reviewOnly);
        return result;
    }

    public void ValidateResult(DictionaryAiIdentityStageRequest request, object result) =>
        ValidateStageResult(request, result, false);

    public void ValidateReviewResult(DictionaryAiIdentityStageRequest request, object result) =>
        ValidateStageResult(request, result, true);

    private void ValidateStageResult(DictionaryAiIdentityStageRequest request, object result, bool reviewOnly)
    {
        if (request.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
        {
            if (result is not DictionaryCoreCoverageDiagnosticResult diagnostic) throw Reject("invalid_response");
            new DictionaryCoreCoverageDiagnosticsContract().ValidateResult(request, diagnostic, reviewOnly);
            return;
        }
        ValidateRequest(request);
        using var envelope = JsonSerializer.SerializeToDocument(result, result.GetType(), Json);
        if (envelope.RootElement.GetProperty("schemaVersion").GetString() != request.SchemaVersion
            || envelope.RootElement.GetProperty("stage").GetString() != request.Stage)
        {
            throw Reject("invalid_response");
        }

        switch (request.LegacyRequest, SemanticResult(result))
        {
            case (DictionaryAiSenseInventoryRequest input, DictionaryAiSenseInventoryResult output):
                Core.ValidateResult(input, output); break;
            case (DictionaryAiTranslationCompletionRequest input, DictionaryAiTranslationCompletionResult output):
                if (reviewOnly) Core.ValidateReviewResult(input, output);
                else Core.ValidateResult(input, output);
                if (output.Data?.NewTranslations.Any(item => item.TargetLookup?.Forms.Count > 32
                    || item.TargetLookup?.Lemma.Length > 256) == true) throw Reject("target_form_limit");
                break;
            case (DictionaryAiGrammarRequest input, DictionaryAiGrammarResult output):
                Grammar.ValidateResult(input, output);
                var separability = request.LexicalIdentity.VariantCode == "separable_prefix_stress"
                    ? "separable" : "non_separable";
                if (output.Data?.Additions.Classification.Any(item => item.Key == "separability"
                    && item.AssessmentStatus == "known" && (item.Values.Count != 1 || item.Values[0] != separability)) == true)
                    throw Reject("identity_conflict");
                break;
            case (DictionaryAiLexicalRelationsRequest input, DictionaryAiLexicalRelationsResult output):
                Relations.ValidateResult(input, output); break;
            case (DictionaryAiPronunciationRequest input, DictionaryAiPronunciationResult output):
                if (reviewOnly) Pronunciation.ValidateReviewResult(input, output);
                else Pronunciation.ValidateResult(input, output);
                break;
            case (DictionaryCoreCoverageRequest input, DictionaryCoreCoverageResult output):
                if (reviewOnly) Coverage.ValidateReviewResult(input, output);
                else Coverage.ValidateResult(input, output);
                break;
            default: throw Reject("invalid_response");
        }
    }

    public static object SemanticResult(object result) => result switch
    {
        DictionaryCoreCoverageDiagnosticResult value => DictionaryCoreCoverageDiagnosticsContract.Semantic(value),
        DictionaryAiSenseInventoryResult value => value with { SchemaVersion = DictionaryAiEnrichmentContract.SenseInventorySchemaVersion },
        DictionaryAiTranslationCompletionResult value => value with { SchemaVersion = DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion },
        DictionaryAiGrammarResult value => value with { SchemaVersion = DictionaryAiGrammarContract.SchemaVersion },
        DictionaryAiLexicalRelationsResult value => value with { SchemaVersion = DictionaryAiLexicalRelationsContract.SchemaVersion },
        DictionaryAiPronunciationResult value => value with { SchemaVersion = DictionaryAiPronunciationContract.SchemaVersion },
        DictionaryCoreCoverageResult value => value with { SchemaVersion = DictionaryCoreCoverageContract.SchemaVersion },
        _ => throw Reject("invalid_response")
    };

    public static string Status(object result) => JsonSerializer.SerializeToElement(result, result.GetType(), Json)
        .GetProperty("status").GetString()!;
    public static void RequirePilot(string learning, string reference, string profile)
    {
        if (learning != "de" || reference != "en" || profile != "de-verb-v1") throw Reject("unsupported_profile");
    }

    private static DictionaryAiQueryResolutionRequest Legacy(DictionaryAiIdentityQueryRequest request) =>
        new(request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
            request.CompletenessProfileVersion, request.ExistingData.Select(owner =>
                new DictionaryAiExistingLexeme(owner.Reference, owner.Lemma, owner.PartOfSpeechCode, owner.EntryKind)).ToArray());

    private static DictionaryAiContractException Reject(string code) => new(code);
}

