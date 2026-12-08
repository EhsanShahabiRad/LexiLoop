namespace LexiLoop.Application.Dictionary.Ai;

public static class DictionaryAiRuntimeValidation
{
    private static readonly string[] Languages = ["de", "en"];
    private static readonly string[] Parts = ["adjective", "adverb", "interjection", "numeral",
        "pronoun", "noun", "verb", "adposition", "function_word", "phrase"];
    private static readonly DictionaryAiComponentLimits Limits = new(4096, 64, 256, 32, 128, 8, 8, 16, 262144);
    private static readonly DictionaryAiQueryResolutionContract Query = new(new(256, 256, 16, 32768), Languages, Parts);
    private static readonly DictionaryAiEnrichmentContract Core = new(new(4096, 64, 8, 256, 262144), Languages, Parts);
    private static readonly DictionaryAiGrammarContract Grammar = new(Limits, Languages, Parts);
    private static readonly DictionaryAiLexicalRelationsContract Relations = new(Limits, Languages, Parts);
    private static readonly DictionaryAiPronunciationContract Pronunciation = new(Limits, 256,
        "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ", Languages, Parts);

    private static void RequireCompleted(string status, int corrections)
    {
        if (corrections != 0) throw new DictionaryAiProviderException("correction_required");
        if (status != "completed") throw new DictionaryAiProviderException(status switch
        {
            "not_found" => "not_found", "invalid_input" => "invalid_input",
            "uncertain" => "insufficient_confidence", "refused" => "provider_refusal",
            _ => "provider_unavailable"
        });
    }

    public static void Validate(DictionaryAiStageWork work, object result)
    {
        if (work.Request is DictionaryVerbCoreV2Request or DictionarySenseDetailsV2Request or DictionaryVerbResolutionRequest or DictionaryVerbCoreRequest or DictionarySenseDetailsRequest or DictionaryVerbGrammarSectionRequest)
        {
            DictionaryLazyContract.ValidateResult(work.Request, result);
            using var lazy = System.Text.Json.JsonSerializer.SerializeToDocument(result, result.GetType(),
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            RequireCompleted(lazy.RootElement.GetProperty("status").GetString()!,
                lazy.RootElement.GetProperty("correctionProposals").GetArrayLength());
            return;
        }
        var status = string.Empty;
        var corrections = 0;
        if (work.Request is DictionaryAiIdentityQueryRequest identityQuery && result is DictionaryAiIdentityQueryResult identityResult)
        {
            new DictionaryAiIdentityContract().ValidateResult(identityQuery, identityResult);
            RequireCompleted(identityResult.Status, identityResult.CorrectionProposals.Count);
            return;
        }
        if (work.Request is DictionaryAiIdentityStageRequest identityStage)
        {
            new DictionaryAiIdentityContract().ValidateResult(identityStage, result);
            using var envelope = System.Text.Json.JsonSerializer.SerializeToDocument(result, result.GetType(),
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            RequireCompleted(envelope.RootElement.GetProperty("status").GetString()!,
                envelope.RootElement.GetProperty("correctionProposals").GetArrayLength());
            return;
        }

        switch (work.Request, result)
        {
            case (DictionaryAiQueryResolutionRequest request, DictionaryAiQueryResolutionResult response):
                Query.ValidateResult(request, response);
                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            case (DictionaryAiSenseInventoryRequest request, DictionaryAiSenseInventoryResult response):
                Core.ValidateResult(request, response);
                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            case (DictionaryAiTranslationCompletionRequest request, DictionaryAiTranslationCompletionResult response):
                Core.ValidateResult(request, response);
                if (response.Data?.NewTranslations.Any(item => item.TargetLookup is not null
                    && (item.TargetLookup.Lemma.Length > 256 || item.TargetLookup.Forms.Count > 32)) == true)
                {
                    throw new DictionaryAiProviderException("target_form_limit");
                }

                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            case (DictionaryAiGrammarRequest request, DictionaryAiGrammarResult response):
                Grammar.ValidateResult(request, response);
                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            case (DictionaryAiLexicalRelationsRequest request, DictionaryAiLexicalRelationsResult response):
                Relations.ValidateResult(request, response);
                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            case (DictionaryAiPronunciationRequest request, DictionaryAiPronunciationResult response):
                Pronunciation.ValidateResult(request, response);
                status = response.Status;
                corrections = response.CorrectionProposals.Count;
                break;
            default:
                throw new DictionaryAiProviderException("invalid_stage_result");
        }

        RequireCompleted(status, corrections);
    }
}
