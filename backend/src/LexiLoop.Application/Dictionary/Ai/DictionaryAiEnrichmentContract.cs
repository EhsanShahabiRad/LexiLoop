using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiEnrichmentContract
{
    public const string SenseInventorySchemaVersion = "lexiloop-ai-sense-inventory-v1";
    public const string TranslationCompletionSchemaVersion = "lexiloop-ai-translation-completion-v1";

    private static readonly HashSet<string> EntryKinds =
        ["word", "phrase", "expression", "abbreviation", "symbol"];

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 16
    };

    private readonly DictionaryAiEnrichmentLimits limits;
    private readonly HashSet<string> languageCodes;
    private readonly HashSet<string> partOfSpeechCodes;

    public DictionaryAiEnrichmentContract(
        DictionaryAiEnrichmentLimits limits,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(supportedLanguageCodes);
        ArgumentNullException.ThrowIfNull(supportedPartOfSpeechCodes);

        if (limits.MaxTextLength <= 0 || limits.MaxSenses <= 0
            || limits.MaxTranslationsPerSense <= 0 || limits.MaxForms <= 0
            || limits.MaxResponseLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limits));
        }

        this.limits = limits;
        languageCodes = new(supportedLanguageCodes, StringComparer.Ordinal);
        partOfSpeechCodes = new(supportedPartOfSpeechCodes, StringComparer.Ordinal);

        if (languageCodes.Count < 2 || partOfSpeechCodes.Count == 0
            || languageCodes.Any(code => !IsIdentifier(code))
            || partOfSpeechCodes.Any(code => !IsIdentifier(code)))
        {
            throw new ArgumentException("Supported dictionary reference codes are required.");
        }
    }

    public void ValidateRequest(DictionaryAiSenseInventoryRequest request)
    {
        if (request is null)
        {
            throw Reject("invalid_request");
        }

        ValidateContext(request.QueryText, request.QueryLanguage, request.LearningLanguage,
            request.ReferenceLanguage, request.CompletenessProfileVersion, request.ExistingData, false);
    }

    public void ValidateRequest(DictionaryAiTranslationCompletionRequest request)
    {
        if (request is null)
        {
            throw Reject("invalid_request");
        }

        ValidateContext(request.QueryText, request.QueryLanguage, request.LearningLanguage,
            request.ReferenceLanguage, request.CompletenessProfileVersion, request.ExistingData, true);
    }

    public DictionaryAiSenseInventoryResult ReadSenseInventoryResponse(
        DictionaryAiSenseInventoryRequest request,
        string responseJson)
    {
        ValidateRequest(request);
        var result = ReadJson<DictionaryAiSenseInventoryResult>(responseJson);
        ValidateResult(request, result);
        return result;
    }

    public DictionaryAiTranslationCompletionResult ReadTranslationCompletionResponse(
        DictionaryAiTranslationCompletionRequest request,
        string responseJson)
    {
        ValidateRequest(request);
        var result = ReadJson<DictionaryAiTranslationCompletionResult>(responseJson);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateResult(
        DictionaryAiSenseInventoryRequest request,
        DictionaryAiSenseInventoryResult result)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SenseInventorySchemaVersion
            || result.Stage != request.Stage || result.CorrectionProposals is null)
        {
            throw Reject("invalid_response");
        }

        if (result.Status != "completed")
        {
            ValidateFailure(result.Status, result.ReasonCode, result.Data,
                result.CorrectionProposals, request.ExistingData.Senses.Count == 0);
            return;
        }

        var data = result.Data;
        if (result.ReasonCode is not null || data is null || data.AcceptedSenseRefs is null
            || data.NewSenses is null
            || (long)request.ExistingData.Senses.Count + data.NewSenses.Count > limits.MaxSenses)
        {
            throw Reject("invalid_response");
        }

        var knownReferences = request.ExistingData.Senses.Select(sense => sense.Reference)
            .ToHashSet(StringComparer.Ordinal);
        ValidateAccounting(knownReferences, data.AcceptedSenseRefs,
            result.CorrectionProposals, request.LearningLanguage, "meaning_mismatch");

        if (knownReferences.Count == 0 && data.NewSenses.Count == 0)
        {
            throw Reject("incomplete_assessment");
        }

        var definitions = request.ExistingData.Senses
            .Where(sense => sense.DefinitionText is not null
                && (sense.DefinitionLanguage is null || sense.DefinitionLanguage == request.LearningLanguage))
            .Select(sense => Identity(sense.DefinitionText!))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var sense in data.NewSenses)
        {
            if (sense is null || sense.DefinitionLanguage != request.LearningLanguage
                || !IsText(sense.DefinitionText) || !IsOptionalText(sense.UsageNote)
                || !IsOptionalText(sense.RegisterLabel) || !IsOptionalText(sense.DomainLabel))
            {
                throw Reject("invalid_sense");
            }

            if (!definitions.Add(Identity(sense.DefinitionText)))
            {
                throw Reject("duplicate_sense");
            }
        }
    }

    public void ValidateResult(
        DictionaryAiTranslationCompletionRequest request,
        DictionaryAiTranslationCompletionResult result) => ValidateTranslationResult(request, result, false);

    public void ValidateReviewResult(
        DictionaryAiTranslationCompletionRequest request,
        DictionaryAiTranslationCompletionResult result) => ValidateTranslationResult(request, result, true);

    private void ValidateTranslationResult(
        DictionaryAiTranslationCompletionRequest request,
        DictionaryAiTranslationCompletionResult result, bool reviewOnly)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != TranslationCompletionSchemaVersion
            || result.Stage != request.Stage || result.CorrectionProposals is null)
        {
            throw Reject("invalid_response");
        }

        if (result.Status != "completed")
        {
            ValidateFailure(result.Status, result.ReasonCode, result.Data,
                result.CorrectionProposals, false);
            return;
        }

        var data = result.Data;
        var maximumTranslations = (long)limits.MaxSenses * limits.MaxTranslationsPerSense;
        if (result.ReasonCode is not null || data is null || data.AcceptedTranslationRefs is null
            || data.NewTranslations is null || data.NewTranslations.Count > maximumTranslations)
        {
            throw Reject("invalid_response");
        }

        var senses = request.ExistingData.Senses.ToDictionary(sense => sense.Reference, StringComparer.Ordinal);
        var knownTranslations = request.ExistingData.Senses
            .SelectMany(sense => sense.Translations.Select(translation => (Sense: sense, Translation: translation)))
            .ToDictionary(item => item.Translation.Reference, StringComparer.Ordinal);
        ValidateAccounting(knownTranslations.Keys.ToHashSet(StringComparer.Ordinal),
            data.AcceptedTranslationRefs, result.CorrectionProposals,
            request.ReferenceLanguage, "translation_mismatch");

        var coveredSenses = data.AcceptedTranslationRefs
            .Select(reference => knownTranslations[reference].Sense.Reference)
            .ToHashSet(StringComparer.Ordinal);
        if (reviewOnly)
        {
            foreach (var proposal in result.CorrectionProposals)
                coveredSenses.Add(knownTranslations[proposal.TargetRef].Sense.Reference);
        }

        var identities = knownTranslations.Values
            .Select(item => (item.Sense.Reference, Text: Identity(item.Translation.TranslationText)))
            .ToHashSet();
        var translationCounts = data.AcceptedTranslationRefs
            .GroupBy(reference => knownTranslations[reference].Sense.Reference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        foreach (var translation in data.NewTranslations)
        {
            if (translation is null || translation.SenseRef is null
                || !senses.ContainsKey(translation.SenseRef)
                || translation.TranslationLanguage != request.ReferenceLanguage
                || !IsText(translation.TranslationText)
                || !IsOptionalText(translation.UsageNote)
                || !IsOptionalText(translation.RegisterLabel))
            {
                throw Reject("invalid_translation");
            }

            if (!identities.Add((translation.SenseRef, Identity(translation.TranslationText))))
            {
                throw Reject("duplicate_translation");
            }

            translationCounts.TryGetValue(translation.SenseRef, out var count);
            if (count >= limits.MaxTranslationsPerSense)
            {
                throw Reject("translation_limit");
            }

            translationCounts[translation.SenseRef] = count + 1;
            coveredSenses.Add(translation.SenseRef);
            ValidateTargetLookup(translation.TargetLookup);
        }

        if (coveredSenses.Count != senses.Count)
        {
            throw Reject("incomplete_translations");
        }
    }

    private void ValidateContext(
        string queryText,
        string queryLanguage,
        string learningLanguage,
        string referenceLanguage,
        string profileVersion,
        DictionaryAiEnrichmentContext context,
        bool requireSenses)
    {
        if (!IsText(queryText) || !languageCodes.Contains(learningLanguage)
            || !languageCodes.Contains(referenceLanguage) || learningLanguage == referenceLanguage
            || (queryLanguage != learningLanguage && queryLanguage != referenceLanguage)
            || !IsIdentifier(profileVersion) || context is null
            || !IsReference(context.LexemeRef) || !IsText(context.Lemma)
            || !partOfSpeechCodes.Contains(context.PartOfSpeechCode)
            || !EntryKinds.Contains(context.EntryKind) || context.Senses is null
            || context.Senses.Count > limits.MaxSenses || (requireSenses && context.Senses.Count == 0))
        {
            throw Reject("invalid_request");
        }

        var references = new HashSet<string>(StringComparer.Ordinal) { context.LexemeRef };
        foreach (var sense in context.Senses)
        {
            if (sense is null || !IsReference(sense.Reference) || !references.Add(sense.Reference)
                || !IsOptionalText(sense.DefinitionText)
                || (sense.DefinitionLanguage is not null && !languageCodes.Contains(sense.DefinitionLanguage))
                || !IsOptionalText(sense.UsageNote) || !IsOptionalText(sense.RegisterLabel)
                || !IsOptionalText(sense.DomainLabel) || sense.Translations is null
                || sense.Translations.Count > limits.MaxTranslationsPerSense)
            {
                throw Reject("invalid_request");
            }

            var translationTexts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var translation in sense.Translations)
            {
                if (translation is null || !IsReference(translation.Reference)
                    || !references.Add(translation.Reference) || !IsText(translation.TranslationText)
                    || translation.TranslationLanguage != referenceLanguage
                    || !IsOptionalText(translation.UsageNote) || !IsOptionalText(translation.RegisterLabel)
                    || !translationTexts.Add(Identity(translation.TranslationText)))
                {
                    throw Reject("invalid_request");
                }
            }
        }
    }

    private void ValidateAccounting(
        HashSet<string> knownReferences,
        IReadOnlyList<string> acceptedReferences,
        IReadOnlyList<DictionaryAiCorrectionProposal> proposals,
        string proposedLanguage,
        string mismatchReason)
    {
        if (acceptedReferences.Count > knownReferences.Count || proposals.Count > knownReferences.Count)
        {
            throw Reject("invalid_references");
        }

        var accountedReferences = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in acceptedReferences)
        {
            if (reference is null || !knownReferences.Contains(reference)
                || !accountedReferences.Add(reference))
            {
                throw Reject("invalid_references");
            }
        }

        foreach (var proposal in proposals)
        {
            if (proposal is null || proposal.TargetRef is null
                || !knownReferences.Contains(proposal.TargetRef)
                || !accountedReferences.Add(proposal.TargetRef)
                || (proposal.ReasonCode != mismatchReason
                    && proposal.ReasonCode is not ("suspected_duplicate" or "uncertain_content"))
                || !IsOptionalText(proposal.ProposedText)
                || ((proposal.ProposedText is null) != (proposal.ProposedLanguage is null))
                || (proposal.ProposedLanguage is not null && proposal.ProposedLanguage != proposedLanguage))
            {
                throw Reject("invalid_proposal");
            }
        }

        if (!accountedReferences.SetEquals(knownReferences))
        {
            throw Reject("incomplete_assessment");
        }
    }

    private void ValidateTargetLookup(DictionaryAiTargetLookup? lookup)
    {
        if (lookup is null)
        {
            return;
        }

        if (!IsText(lookup.Lemma) || lookup.Forms is null || lookup.Forms.Count > limits.MaxForms
            || (lookup.EntryKind is not null && !EntryKinds.Contains(lookup.EntryKind))
            || (lookup.PartOfSpeechCode is null && lookup.Forms.Count != 0)
            || (lookup.PartOfSpeechCode is not null
                && (!partOfSpeechCodes.Contains(lookup.PartOfSpeechCode) || lookup.EntryKind is null)))
        {
            throw Reject("invalid_target_lookup");
        }

        var forms = new HashSet<(string Text, string Type)>();
        foreach (var form in lookup.Forms)
        {
            if (form is null || !IsText(form.FormText) || form.FormText.Any(char.IsWhiteSpace)
                || !IsIdentifier(form.FormType) || !forms.Add((Identity(form.FormText), form.FormType)))
            {
                throw Reject("invalid_target_lookup");
            }
        }
    }

    private static void ValidateFailure(
        string status,
        string? reasonCode,
        object? data,
        IReadOnlyList<DictionaryAiCorrectionProposal> proposals,
        bool allowNotFound)
    {
        var expectedReason = status switch
        {
            "not_found" when allowNotFound => "no_senses_found",
            "invalid_input" => "invalid_stage_input",
            "uncertain" => "insufficient_confidence",
            "refused" => "provider_refusal",
            _ => null
        };
        if (expectedReason is null || reasonCode != expectedReason || data is not null || proposals.Count != 0)
        {
            throw Reject("invalid_response");
        }
    }

    private T ReadJson<T>(string responseJson) where T : class
    {
        if (string.IsNullOrWhiteSpace(responseJson) || responseJson.Length > limits.MaxResponseLength)
        {
            throw Reject("response_limit");
        }

        try
        {
            using var document = JsonDocument.Parse(
                responseJson, new JsonDocumentOptions { MaxDepth = SerializerOptions.MaxDepth });
            RejectDuplicateProperties(document.RootElement);
            return document.RootElement.Deserialize<T>(SerializerOptions) ?? throw Reject("invalid_response");
        }
        catch (JsonException)
        {
            throw Reject("invalid_json");
        }
    }

    private static void RejectDuplicateProperties(JsonElement element)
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

                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                RejectDuplicateProperties(child);
            }
        }
    }

    private bool IsOptionalText(string? value) => value is null || IsText(value);

    private bool IsText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limits.MaxTextLength
            || value != value.Trim() || value.Any(char.IsControl))
        {
            return false;
        }

        try
        {
            _ = Identity(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string Identity(string value) => value.Normalize(NormalizationForm.FormC);

    private static bool IsReference(string? value) => IsIdentifier(value) && !Guid.TryParse(value, out _);

    private static bool IsIdentifier(string? value)
    {
        return value is { Length: > 0 and <= 64 }
            && Regex.IsMatch(value, "\\A[a-zA-Z][a-zA-Z0-9_.-]*\\z", RegexOptions.CultureInvariant);
    }

    private static DictionaryAiContractException Reject(string reasonCode) => new(reasonCode);
}
