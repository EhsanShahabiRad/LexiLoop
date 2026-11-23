using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

internal sealed class DictionaryAiComponentContractGuard
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 16
    };

    private readonly HashSet<string> languageCodes;
    private readonly HashSet<string> partOfSpeechCodes;

    internal DictionaryAiComponentLimits Limits { get; }

    internal DictionaryAiComponentContractGuard(
        DictionaryAiComponentLimits limits,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(supportedLanguageCodes);
        ArgumentNullException.ThrowIfNull(supportedPartOfSpeechCodes);
        if (limits.MaxTextLength <= 0 || limits.MaxSenses <= 0 || limits.MaxForms <= 0
            || limits.MaxProfiles <= 0 || limits.MaxParadigmSlots <= 0 || limits.MaxAlternatives <= 0
            || limits.MaxComplements <= 0 || limits.MaxRelationsPerAssessment <= 0
            || limits.MaxResponseLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limits));
        }

        Limits = limits;
        languageCodes = new(supportedLanguageCodes, StringComparer.Ordinal);
        partOfSpeechCodes = new(supportedPartOfSpeechCodes, StringComparer.Ordinal);
        if (languageCodes.Count < 2 || partOfSpeechCodes.Count == 0
            || languageCodes.Any(code => !IsIdentifier(code))
            || partOfSpeechCodes.Any(code => !IsIdentifier(code)))
        {
            throw new ArgumentException("Supported dictionary reference codes are required.");
        }
    }

    internal HashSet<string> ValidateContext(
        string queryText,
        string queryLanguage,
        string learningLanguage,
        string referenceLanguage,
        string profileVersion,
        DictionaryAiComponentContext context)
    {
        if (!IsText(queryText) || !languageCodes.Contains(learningLanguage)
            || !languageCodes.Contains(referenceLanguage) || learningLanguage == referenceLanguage
            || (queryLanguage != learningLanguage && queryLanguage != referenceLanguage)
            || !IsIdentifier(profileVersion) || context is null || !IsReference(context.LexemeRef)
            || !IsText(context.Lemma) || !partOfSpeechCodes.Contains(context.PartOfSpeechCode)
            || context.EntryKind is not ("word" or "phrase" or "expression" or "abbreviation" or "symbol")
            || context.Senses is null || context.Senses.Count == 0 || context.Senses.Count > Limits.MaxSenses)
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
                || !IsOptionalText(sense.DomainLabel))
            {
                throw Reject("invalid_request");
            }
        }

        return references;
    }

    internal void ValidateAccounting(
        HashSet<string> knownReferences,
        IReadOnlyList<string> acceptedReferences,
        IReadOnlyList<DictionaryAiCorrectionProposal> proposals,
        string language,
        string mismatchReason,
        bool allowProposedText)
    {
        if (acceptedReferences.Count > knownReferences.Count || proposals.Count > knownReferences.Count)
        {
            throw Reject("invalid_references");
        }

        var accounted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in acceptedReferences)
        {
            if (reference is null || !knownReferences.Contains(reference) || !accounted.Add(reference))
            {
                throw Reject("invalid_references");
            }
        }

        foreach (var proposal in proposals)
        {
            if (proposal is null || proposal.TargetRef is null
                || !knownReferences.Contains(proposal.TargetRef) || !accounted.Add(proposal.TargetRef)
                || (proposal.ReasonCode != mismatchReason
                    && proposal.ReasonCode is not ("suspected_duplicate" or "uncertain_content"))
                || !IsOptionalText(proposal.ProposedText)
                || ((proposal.ProposedText is null) != (proposal.ProposedLanguage is null))
                || (!allowProposedText && proposal.ProposedText is not null)
                || (proposal.ProposedLanguage is not null && proposal.ProposedLanguage != language))
            {
                throw Reject("invalid_proposal");
            }
        }

        if (!accounted.SetEquals(knownReferences))
        {
            throw Reject("incomplete_assessment");
        }
    }

    internal static void ValidateFailure(
        string status,
        string? reasonCode,
        object? data,
        IReadOnlyList<DictionaryAiCorrectionProposal> proposals)
    {
        var expectedReason = status switch
        {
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

    internal T ReadJson<T>(string responseJson) where T : class
    {
        if (string.IsNullOrWhiteSpace(responseJson) || responseJson.Length > Limits.MaxResponseLength)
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

    internal bool IsText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > Limits.MaxTextLength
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

    internal bool IsOptionalText(string? value) => value is null || IsText(value);

    internal static string Identity(string value) => value.Normalize(NormalizationForm.FormC);

    internal static bool IsReference(string? value) => IsIdentifier(value) && !Guid.TryParse(value, out _);

    internal static bool IsIdentifier(string? value) => value is { Length: > 0 and <= 64 }
        && Regex.IsMatch(value, "\\A[a-zA-Z][a-zA-Z0-9_.-]*\\z", RegexOptions.CultureInvariant);

    internal static DictionaryAiContractException Reject(string reasonCode) => new(reasonCode);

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
}
