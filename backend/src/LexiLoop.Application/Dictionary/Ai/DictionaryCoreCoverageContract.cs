using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryCoreCoverageContract
{
    public const string SchemaVersion = "lexiloop-ai-core-coverage-v1";
    public const string PromptVersion = "lexiloop-openai-core-coverage-prompt-v1";
    public const string LimitsVersion = "lexiloop-ai-core-coverage-limits-v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 16
    };
    private readonly DictionaryAiEnrichmentContract enrichment = new(new(4096, 64, 8, 32, 262144),
        ["de", "en"], ["adjective", "adverb", "interjection", "numeral", "pronoun", "noun", "verb",
            "adposition", "function_word", "phrase"]);

    public void ValidateRequest(DictionaryCoreCoverageRequest request)
    {
        if (request is null || request.LearningLanguage != "de" || request.ReferenceLanguage != "en"
            || request.QueryLanguage != "de" || request.CompletenessProfileVersion != "de-verb-v1"
            || request.ExistingData is null || request.ExistingData.PartOfSpeechCode != "verb"
            || request.QueryText != request.ExistingData.Lemma || request.QueryText.Length > 256
            || request.ExistingData.Senses is null || request.ExistingData.Senses.Count == 0)
        {
            throw Reject("invalid_request");
        }

        enrichment.ValidateRequest(SenseRequest(request));
    }

    public DictionaryCoreCoverageResult ReadResponse(DictionaryCoreCoverageRequest request, string responseJson) =>
        ReadResponseCore(request, responseJson, false);

    public DictionaryCoreCoverageResult ReadReviewResponse(DictionaryCoreCoverageRequest request, string responseJson) =>
        ReadResponseCore(request, responseJson, true);

    private DictionaryCoreCoverageResult ReadResponseCore(
        DictionaryCoreCoverageRequest request, string responseJson, bool reviewOnly)
    {
        ValidateRequest(request);
        if (string.IsNullOrWhiteSpace(responseJson) || responseJson.Length > 262144)
        {
            throw Reject("response_limit");
        }

        try
        {
            using var document = JsonDocument.Parse(responseJson, new JsonDocumentOptions { MaxDepth = 16 });
            UniqueProperties(document.RootElement);
            var result = document.RootElement.Deserialize<DictionaryCoreCoverageResult>(Json)
                ?? throw Reject("invalid_response");
            ValidateResultCore(request, result, reviewOnly);
            return result;
        }
        catch (JsonException)
        {
            throw Reject("invalid_json");
        }
    }

    public void ValidateResult(DictionaryCoreCoverageRequest request, DictionaryCoreCoverageResult result) =>
        ValidateResultCore(request, result, false);

    public void ValidateReviewResult(DictionaryCoreCoverageRequest request, DictionaryCoreCoverageResult result) =>
        ValidateResultCore(request, result, true);

    private void ValidateResultCore(
        DictionaryCoreCoverageRequest request, DictionaryCoreCoverageResult result, bool reviewOnly)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != request.Stage
            || result.CorrectionProposals is null)
        {
            throw Reject("invalid_response");
        }

        if (result.CorrectionProposals.Count != 0 && !reviewOnly)
        {
            throw Reject("correction_required");
        }

        if (result.Status != "completed")
        {
            if (result.CorrectionProposals.Count != 0) throw Reject("invalid_response");
            var reason = result.Status switch
            {
                "invalid_input" => "invalid_stage_input",
                "uncertain" => "insufficient_confidence",
                "refused" => "provider_refusal",
                _ => null
            };
            if (reason is null || result.ReasonCode != reason || result.Data is not null)
            {
                throw Reject("invalid_response");
            }

            return;
        }

        var data = result.Data;
        if (result.ReasonCode is not null || data is null || data.AssessmentStatus != "assessed"
            || data.AcceptedSenseRefs is null || data.NewSenses is null
            || data.AcceptedTranslationRefs is null || data.NewTranslations is null
            || data.NewSenses.Any(item => item is null || item.Sense is null))
        {
            throw Reject("incomplete_assessment");
        }

        var senseReferences = request.ExistingData.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        var translationReferences = request.ExistingData.Senses.SelectMany(sense => sense.Translations)
            .Select(translation => translation.Reference).ToHashSet(StringComparer.Ordinal);
        if (result.CorrectionProposals.Any(proposal => proposal is null
            || !senseReferences.Contains(proposal.TargetRef) && !translationReferences.Contains(proposal.TargetRef)))
            throw Reject("invalid_references");
        var senseCorrections = result.CorrectionProposals.Where(proposal => senseReferences.Contains(proposal.TargetRef)).ToArray();
        var translationCorrections = result.CorrectionProposals.Where(proposal => translationReferences.Contains(proposal.TargetRef)).ToArray();

        enrichment.ValidateResult(SenseRequest(request), new(
            DictionaryAiEnrichmentContract.SenseInventorySchemaVersion, request.Stage, "completed",
            new(data.AcceptedSenseRefs, data.NewSenses.Select(item => item.Sense).ToArray()), senseCorrections, null));
        var references = request.ExistingData.Senses.SelectMany(sense =>
            sense.Translations.Select(translation => translation.Reference).Prepend(sense.Reference))
            .Append(request.ExistingData.LexemeRef).ToHashSet(StringComparer.Ordinal);
        foreach (var item in data.NewSenses)
        {
            if (item.Reference is not { Length: > 0 and <= 64 }
                || !Regex.IsMatch(item.Reference, "\\A[a-zA-Z][a-zA-Z0-9_.-]*\\z", RegexOptions.CultureInvariant)
                || Guid.TryParse(item.Reference, out _) || !references.Add(item.Reference))
            {
                throw Reject("invalid_references");
            }
        }

        var senses = request.ExistingData.Senses.Concat(data.NewSenses.Select(item =>
            new DictionaryAiSenseContext(item.Reference, item.Sense.DefinitionText, item.Sense.DefinitionLanguage,
                item.Sense.UsageNote, item.Sense.RegisterLabel, item.Sense.DomainLabel, []))).ToArray();
        if (senses.Any(sense => string.IsNullOrWhiteSpace(sense.DefinitionText)))
        {
            throw Reject("incomplete_assessment");
        }

        var translationRequest = new DictionaryAiTranslationCompletionRequest(request.QueryText,
            request.QueryLanguage, "de", "en", request.CompletenessProfileVersion,
            request.ExistingData with { Senses = senses });
        var translationResult = new DictionaryAiTranslationCompletionResult(
            DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion, "translation_completion", "completed",
            new(data.AcceptedTranslationRefs, data.NewTranslations), translationCorrections, null);
        if (reviewOnly) enrichment.ValidateReviewResult(translationRequest, translationResult);
        else enrichment.ValidateResult(translationRequest, translationResult);
        if (data.NewTranslations.Any(item => item.TargetLookup is not null
            && (item.TargetLookup.Lemma.Length > 256 || item.TargetLookup.Forms.Count > 32)))
        {
            throw Reject("target_form_limit");
        }
    }

    private static DictionaryAiSenseInventoryRequest SenseRequest(DictionaryCoreCoverageRequest request) =>
        new(request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
            request.CompletenessProfileVersion, request.ExistingData);

    private static void UniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw Reject("duplicate_property");
                }

                UniqueProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                UniqueProperties(child);
            }
        }
    }

    private static DictionaryAiContractException Reject(string reason) => new(reason);
}
