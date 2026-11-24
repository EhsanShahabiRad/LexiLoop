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

    public static void Validate(DictionaryAiStageWork work, object result)
    {
        var status = string.Empty;
        var corrections = 0;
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

        if (corrections != 0)
        {
            throw new DictionaryAiProviderException("correction_required");
        }

        if (status != "completed")
        {
            throw new DictionaryAiProviderException(status switch
            {
                "not_found" => "not_found",
                "invalid_input" => "invalid_input",
                _ => "provider_unavailable"
            });
        }
    }
}
