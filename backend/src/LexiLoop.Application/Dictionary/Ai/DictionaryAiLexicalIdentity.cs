using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiLexicalIdentity(string ProfileVersion, string VariantCode)
{
    public const string Profile = "de-verb-lexical-identity-v1";
    public static readonly IReadOnlyList<string> Variants =
        Array.AsReadOnly(new[] { "simple", "separable_prefix_stress", "inseparable_stem_stress" });

    public void Validate()
    {
        if (ProfileVersion != Profile || !Variants.Contains(VariantCode, StringComparer.Ordinal))
        {
            throw new DictionaryAiContractException("unsupported_identity");
        }
    }
}

public sealed record DictionaryAiIdentityExistingLexeme(
    string Reference, string Lemma, string PartOfSpeechCode, string EntryKind,
    DictionaryAiLexicalIdentity? LexicalIdentity);

public sealed record DictionaryAiIdentityCandidate(
    string Lemma, string PartOfSpeechCode, string EntryKind, string MatchType, string MatchedText,
    string CandidateRef, string? ExistingLexemeRef, DictionaryAiLexicalIdentity? LexicalIdentity);

public sealed record DictionaryAiIdentityQueryRequest(
    string QueryText, string QueryLanguage, string LearningLanguage, string ReferenceLanguage,
    string CompletenessProfileVersion, IReadOnlyList<DictionaryAiIdentityExistingLexeme> ExistingData)
{
    public string SchemaVersion => DictionaryAiIdentityContract.Schema("query_resolution");
    public string Stage => "query_resolution";
}

public sealed record DictionaryAiIdentityQueryData(
    string InputKind, IReadOnlyList<DictionaryAiIdentityCandidate> Candidates);

public sealed record DictionaryAiIdentityQueryResult(
    string SchemaVersion, string Stage, string Status, DictionaryAiIdentityQueryData? Data,
    IReadOnlyList<JsonElement> CorrectionProposals, string? ReasonCode);

public sealed record DictionaryAiIdentityStageRequest(
    string SchemaVersion, string Stage, string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion,
    JsonElement ExistingData)
{
    [JsonIgnore]
    public object LegacyRequest { get; init; } = null!;

    [JsonIgnore]
    public DictionaryAiLexicalIdentity LexicalIdentity { get; init; } = null!;

    [JsonIgnore]
    public IReadOnlyList<DictionaryCoverageSenseEvidence> CoverageEvidence { get; init; } = [];

    public static DictionaryAiIdentityStageRequest Create(object request, DictionaryAiLexicalIdentity identity)
    {
        identity.Validate();
        if (request is not (DictionaryAiSenseInventoryRequest or DictionaryAiTranslationCompletionRequest
            or DictionaryAiGrammarRequest or DictionaryAiLexicalRelationsRequest or DictionaryAiPronunciationRequest
            or DictionaryCoreCoverageRequest))
            throw new DictionaryAiContractException("invalid_request");
        var root = JsonSerializer.SerializeToNode(request, request.GetType(), DictionaryAiIdentityContract.Json)!.AsObject();
        var stage = root["stage"]!.GetValue<string>();
        var coverage = request is DictionaryCoreCoverageRequest;
        var data = root["existingData"] as JsonObject ?? throw new DictionaryAiContractException("invalid_request");
        var owner = stage is "grammar_morphology" or "lexical_relations" or "pronunciation"
            ? data["lexeme"]!.AsObject() : data;
        owner.Add("lexicalIdentity", JsonSerializer.SerializeToNode(identity, DictionaryAiIdentityContract.Json));
        return new(DictionaryAiIdentityContract.Schema(stage, coverage), stage,
            root["queryText"]!.GetValue<string>(), root["queryLanguage"]!.GetValue<string>(),
            root["learningLanguage"]!.GetValue<string>(), root["referenceLanguage"]!.GetValue<string>(),
            root["completenessProfileVersion"]!.GetValue<string>(),
            JsonSerializer.SerializeToElement(data, DictionaryAiIdentityContract.Json))
        {
            LegacyRequest = request,
            LexicalIdentity = identity
        };
    }

    [JsonIgnore]
    public string LexemeRef => (Stage is "grammar_morphology" or "lexical_relations" or "pronunciation"
        ? ExistingData.GetProperty("lexeme") : ExistingData).GetProperty("lexemeRef").GetString()!;
}

public interface IDictionaryAiIdentityProvider
{
    Task<DictionaryAiIdentityQueryResult> ResolveAsync(
        DictionaryAiIdentityQueryRequest request, CancellationToken cancellationToken = default);
    Task<object> ExecuteAsync(DictionaryAiIdentityStageRequest request, CancellationToken cancellationToken = default);
}

public interface IDictionaryAiIdentityRuntimeStore
{
    Guid? IdentityOwnerId(DictionaryAiIdentityCandidate candidate);
    Task<bool> IdentityCoreReadyAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<DictionaryAiIdentityCandidate>> DiscoverIdentityAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken);
    Task<DictionaryAiStageWork?> AcquireIdentityAsync(
        DictionaryResolutionRequest request, DictionaryAiIdentityCandidate? candidate,
        string stage, DateTime deadlineUtc, CancellationToken cancellationToken);
}

