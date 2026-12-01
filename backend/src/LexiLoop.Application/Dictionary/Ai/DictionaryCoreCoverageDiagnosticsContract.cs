using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryCoverageSenseQualifiers(
    bool? Reflexive, bool? Impersonal, IReadOnlyList<string> Transitivity, IReadOnlyList<string> UsageConstraints);
public sealed record DictionaryCoverageSenseEvidence(string SenseRef, DictionaryCoverageSenseQualifiers Qualifiers);
public sealed record DictionaryCoverageFailureDetails(
    string Category, IReadOnlyList<string> AffectedRefs, IReadOnlyList<string> MissingEvidence, string Summary);
public sealed record DictionaryCoreCoverageDiagnosticResult(
    string SchemaVersion, string Stage, string Status, DictionaryCoreCoverageData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode,
    DictionaryCoverageFailureDetails? FailureDetails);

public sealed class DictionaryCoreCoverageDiagnosticsContract
{
    public const string SchemaVersion = "lexiloop-ai-core-coverage-v3";
    public const string PromptVersion = "lexiloop-openai-core-coverage-prompt-v3.1";
    public const string LimitsVersion = "lexiloop-ai-core-coverage-limits-v3";
    public static readonly IReadOnlyList<string> Categories = Array.AsReadOnly(new[]
        { "sense_ambiguity", "conflicting_evidence", "missing_context", "coverage_scope_unclear", "identity_ambiguity" });
    public static readonly IReadOnlyList<string> EvidenceKinds = Array.AsReadOnly(new[]
        { "usage_pattern", "reflexivity", "transitivity", "sense_definition", "translation_context", "lexical_identity" });
    public static readonly IReadOnlyList<string> TransitivityValues = Array.AsReadOnly(new[]
        { "transitive", "intransitive", "ditransitive", "ambitransitive", "impersonal", "copular", "unknown" });
    public static readonly IReadOnlyList<string> UsageValues = Array.AsReadOnly(new[]
        { "imperative", "dative", "accusative", "genitive", "nominative" });

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DictionaryAiComponentContractGuard Guard = new(
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262144), ["de", "en"], ["verb"]);

    public static DictionaryAiIdentityStageRequest Create(DictionaryCoreCoverageRequest core,
        DictionaryAiLexicalIdentity identity, IReadOnlyList<DictionaryCoverageSenseEvidence> evidence)
    {
        var legacy = DictionaryAiIdentityStageRequest.Create(core, identity);
        new DictionaryAiIdentityContract().ValidateRequest(legacy);
        ValidateEvidence(core, evidence);
        var data = JsonNode.Parse(legacy.ExistingData.GetRawText())!.AsObject();
        foreach (var sense in data["senses"]!.AsArray())
        {
            var reference = sense!["reference"]!.GetValue<string>();
            sense.AsObject().Add("qualifiers", JsonSerializer.SerializeToNode(
                evidence.Single(item => item.SenseRef == reference).Qualifiers, Json));
        }
        return legacy with
        {
            SchemaVersion = SchemaVersion,
            ExistingData = JsonSerializer.SerializeToElement(data, Json),
            CoverageEvidence = Array.AsReadOnly(evidence.ToArray())
        };
    }

    public void ValidateRequest(DictionaryAiIdentityStageRequest request)
    {
        if (request is null || request.LegacyRequest is not DictionaryCoreCoverageRequest core
            || request.SchemaVersion != SchemaVersion) throw Reject("invalid_request");
        var expected = Create(core, request.LexicalIdentity, request.CoverageEvidence);
        if (request.Stage != expected.Stage || request.QueryText != expected.QueryText
            || request.QueryLanguage != expected.QueryLanguage || request.LearningLanguage != expected.LearningLanguage
            || request.ReferenceLanguage != expected.ReferenceLanguage
            || request.CompletenessProfileVersion != expected.CompletenessProfileVersion
            || request.ExistingData.GetRawText() != expected.ExistingData.GetRawText())
            throw Reject("invalid_request");
    }

    public DictionaryCoreCoverageDiagnosticResult ReadResponse(
        DictionaryAiIdentityStageRequest request, string json, bool reviewOnly)
    {
        var result = Guard.ReadJson<DictionaryCoreCoverageDiagnosticResult>(json);
        ValidateResult(request, result, reviewOnly);
        return result;
    }

    public void ValidateResult(DictionaryAiIdentityStageRequest request,
        DictionaryCoreCoverageDiagnosticResult result, bool reviewOnly)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != request.Stage)
            throw Reject("invalid_response");
        var core = (DictionaryCoreCoverageRequest)request.LegacyRequest;
        var contract = new DictionaryCoreCoverageContract();
        if (reviewOnly) contract.ValidateReviewResult(core, Semantic(result));
        else contract.ValidateResult(core, Semantic(result));
        if (result.Status != "uncertain")
        {
            if (result.FailureDetails is not null) throw Reject("invalid_diagnostics");
            return;
        }
        var details = result.FailureDetails;
        var known = core.ExistingData.Senses.SelectMany(sense =>
            sense.Translations.Select(item => item.Reference).Prepend(sense.Reference))
            .Append(core.ExistingData.LexemeRef).ToHashSet(StringComparer.Ordinal);
        if (details is null || !Categories.Contains(details.Category)
            || details.AffectedRefs is null || details.AffectedRefs.Count is < 1 or > 64
            || details.AffectedRefs.Any(item => item is null || !known.Contains(item))
            || details.AffectedRefs.Distinct(StringComparer.Ordinal).Count() != details.AffectedRefs.Count
            || details.MissingEvidence is null || details.MissingEvidence.Count > 8
            || details.MissingEvidence.Any(item => !EvidenceKinds.Contains(item))
            || details.MissingEvidence.Distinct(StringComparer.Ordinal).Count() != details.MissingEvidence.Count
            || details.Category == "missing_context" && details.MissingEvidence.Count == 0
            || !SafeSummary(details.Summary))
            throw Reject("invalid_diagnostics");
    }

    public static DictionaryCoreCoverageResult Semantic(DictionaryCoreCoverageDiagnosticResult value) =>
        new(DictionaryCoreCoverageContract.SchemaVersion, value.Stage, value.Status, value.Data,
            value.CorrectionProposals, value.ReasonCode);

    private static void ValidateEvidence(DictionaryCoreCoverageRequest core,
        IReadOnlyList<DictionaryCoverageSenseEvidence> evidence)
    {
        var references = core.ExistingData.Senses.Select(item => item.Reference).ToHashSet(StringComparer.Ordinal);
        if (evidence is null || evidence.Count != references.Count
            || evidence.Any(item => item is null || !references.Contains(item.SenseRef) || item.Qualifiers is null)
            || evidence.Select(item => item.SenseRef).Distinct(StringComparer.Ordinal).Count() != evidence.Count)
            throw Reject("invalid_qualifiers");
        foreach (var item in evidence)
        {
            var qualifiers = item.Qualifiers;
            if (qualifiers.Transitivity is null || qualifiers.Transitivity.Count > 8
                || qualifiers.Transitivity.Any(value => !TransitivityValues.Contains(value))
                || qualifiers.Transitivity.Distinct(StringComparer.Ordinal).Count() != qualifiers.Transitivity.Count
                || qualifiers.UsageConstraints is null || qualifiers.UsageConstraints.Count > 8
                || qualifiers.UsageConstraints.Any(value => !UsageValues.Contains(value))
                || qualifiers.UsageConstraints.Distinct(StringComparer.Ordinal).Count() != qualifiers.UsageConstraints.Count)
                throw Reject("invalid_qualifiers");
        }
    }

    private static bool SafeSummary(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 512 || text.Any(char.IsControl)) return false;
        try { _ = new UTF8Encoding(false, true).GetByteCount(text); return true; }
        catch (EncoderFallbackException) { return false; }
    }

    private static DictionaryAiContractException Reject(string code) => new(code);
}

