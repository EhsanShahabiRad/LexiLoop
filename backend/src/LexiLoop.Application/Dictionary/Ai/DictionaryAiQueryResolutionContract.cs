using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiQueryResolutionContract
{
    public const string SchemaVersion = "lexiloop-ai-query-resolution-v1";
    public const string Stage = "query_resolution";

    private static readonly HashSet<string> EntryKinds =
        ["word", "phrase", "expression", "abbreviation", "symbol"];

    private static readonly HashSet<string> InputKinds =
        ["word", "phrase_or_expression", "sentence_or_free_text", "invalid"];

    private static readonly IReadOnlyDictionary<string, string> FailureReasons =
        new Dictionary<string, string>
        {
            ["not_found"] = "no_lexical_candidate",
            ["invalid_input"] = "invalid_lexical_input",
            ["uncertain"] = "insufficient_confidence",
            ["refused"] = "provider_refusal"
        };

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 16
    };

    private readonly DictionaryAiQueryResolutionLimits limits;
    private readonly HashSet<string> languageCodes;
    private readonly HashSet<string> partOfSpeechCodes;

    public DictionaryAiQueryResolutionContract(
        DictionaryAiQueryResolutionLimits limits,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(supportedLanguageCodes);
        ArgumentNullException.ThrowIfNull(supportedPartOfSpeechCodes);

        if (limits.MaxQueryLength <= 0 || limits.MaxLemmaLength <= 0
            || limits.MaxCandidates <= 0 || limits.MaxResponseLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limits));
        }

        this.limits = limits;
        languageCodes = new HashSet<string>(supportedLanguageCodes, StringComparer.Ordinal);
        partOfSpeechCodes = new HashSet<string>(supportedPartOfSpeechCodes, StringComparer.Ordinal);

        if (languageCodes.Count < 2 || partOfSpeechCodes.Count == 0
            || languageCodes.Any(code => !IsIdentifier(code))
            || partOfSpeechCodes.Any(code => !IsIdentifier(code)))
        {
            throw new ArgumentException("Supported dictionary reference codes are required.");
        }
    }

    public void ValidateRequest(DictionaryAiQueryResolutionRequest request)
    {
        if (request is null
            || !IsText(request.QueryText, limits.MaxQueryLength)
            || !languageCodes.Contains(request.LearningLanguage)
            || !languageCodes.Contains(request.ReferenceLanguage)
            || request.LearningLanguage == request.ReferenceLanguage
            || (request.QueryLanguage != request.LearningLanguage
                && request.QueryLanguage != request.ReferenceLanguage)
            || !IsIdentifier(request.CompletenessProfileVersion)
            || request.ExistingData is null
            || request.ExistingData.Count > limits.MaxCandidates)
        {
            throw Reject("invalid_request");
        }

        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lexeme in request.ExistingData)
        {
            if (lexeme is null || !IsIdentifier(lexeme.Reference)
                || Guid.TryParse(lexeme.Reference, out _)
                || !references.Add(lexeme.Reference)
                || !IsText(lexeme.Lemma, limits.MaxLemmaLength)
                || !partOfSpeechCodes.Contains(lexeme.PartOfSpeechCode)
                || !EntryKinds.Contains(lexeme.EntryKind))
            {
                throw Reject("invalid_request");
            }
        }
    }

    public DictionaryAiQueryResolutionResult ReadResponse(
        DictionaryAiQueryResolutionRequest request,
        string responseJson)
    {
        ValidateRequest(request);

        if (string.IsNullOrWhiteSpace(responseJson) || responseJson.Length > limits.MaxResponseLength)
        {
            throw Reject("response_limit");
        }

        DictionaryAiQueryResolutionResult? result;
        try
        {
            using var document = JsonDocument.Parse(
                responseJson,
                new JsonDocumentOptions { MaxDepth = SerializerOptions.MaxDepth });
            RejectDuplicateProperties(document.RootElement);
            result = document.RootElement.Deserialize<DictionaryAiQueryResolutionResult>(SerializerOptions);
        }
        catch (JsonException)
        {
            throw Reject("invalid_json");
        }

        ValidateResult(request, result!);
        return result!;
    }

    public void ValidateResult(
        DictionaryAiQueryResolutionRequest request,
        DictionaryAiQueryResolutionResult result)
    {
        ValidateRequest(request);

        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != Stage
            || result.CorrectionProposals is null || result.CorrectionProposals.Count != 0)
        {
            throw Reject("invalid_response");
        }

        var data = result.Data;
        if (data is not null
            && (!InputKinds.Contains(data.InputKind) || data.Candidates is null
                || data.Candidates.Count > limits.MaxCandidates))
        {
            throw Reject("invalid_response");
        }

        if (result.Status != "completed")
        {
            if (!FailureReasons.TryGetValue(result.Status ?? string.Empty, out var reasonCode)
                || result.ReasonCode != reasonCode
                || (data is not null && data.Candidates.Count != 0)
                || (result.Status == "not_found" && !IsLexical(data?.InputKind))
                || (result.Status == "invalid_input"
                    && data?.InputKind is not ("invalid" or "sentence_or_free_text")))
            {
                throw Reject("invalid_response");
            }

            return;
        }

        if (result.ReasonCode is not null || data is null || !IsLexical(data.InputKind)
            || data.Candidates.Count == 0)
        {
            throw Reject("invalid_response");
        }

        var identities = new HashSet<(string Lemma, string Pos, string Kind, string Match, string Text)>();
        foreach (var candidate in data.Candidates)
        {
            if (candidate is null || !IsText(candidate.Lemma, limits.MaxLemmaLength)
                || !partOfSpeechCodes.Contains(candidate.PartOfSpeechCode)
                || !EntryKinds.Contains(candidate.EntryKind)
                || candidate.MatchedText != request.QueryText
                || !IsCompatibleMatch(request, candidate.MatchType))
            {
                throw Reject("invalid_candidate");
            }

            if (!identities.Add((
                    candidate.Lemma.Normalize(NormalizationForm.FormC),
                    candidate.PartOfSpeechCode,
                    candidate.EntryKind,
                    candidate.MatchType,
                    candidate.MatchedText.Normalize(NormalizationForm.FormC))))
            {
                throw Reject("duplicate_candidate");
            }
        }
    }

    private static bool IsCompatibleMatch(DictionaryAiQueryResolutionRequest request, string matchType)
    {
        return request.QueryLanguage == request.LearningLanguage
            ? matchType is "headword" or "inflected_form"
            : matchType == "reference_translation";
    }

    private static bool IsLexical(string? inputKind)
    {
        return inputKind is "word" or "phrase_or_expression";
    }

    private static bool IsIdentifier(string? value)
    {
        return value is { Length: > 0 and <= 64 }
            && Regex.IsMatch(value, "\\A[a-zA-Z][a-zA-Z0-9_.-]*\\z", RegexOptions.CultureInvariant);
    }

    private static bool IsText(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength
            || value != value.Trim() || value.Any(char.IsControl))
        {
            return false;
        }

        try
        {
            _ = value.Normalize(NormalizationForm.FormC);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var propertyNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!propertyNames.Add(property.Name))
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

    private static DictionaryAiContractException Reject(string reasonCode)
    {
        return new DictionaryAiContractException(reasonCode);
    }
}
