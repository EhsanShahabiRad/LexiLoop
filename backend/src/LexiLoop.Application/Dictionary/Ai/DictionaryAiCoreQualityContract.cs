using System.Text;
using System.Text.Json;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiCoreQualityItem(string Reference, string Kind, string? ParentSenseRef,
    string Text, string Language, string? UsageNote, string? RegisterLabel, string? DomainLabel,
    DictionaryAiTargetLookup? TargetLookup);
public sealed record DictionaryAiCoreQualityRequest(string SchemaVersion, string Stage, string ParentSchemaVersion,
    string CompletenessProfileVersion, string QueryLanguage, string LearningLanguage, string ReferenceLanguage,
    JsonElement ExistingData, IReadOnlyList<DictionaryAiCoreQualityItem> Candidates);
public sealed record DictionaryAiCoreQualityAssessment(string Reference, string Verdict,
    IReadOnlyList<string> ReasonCodes, string? Summary);
public sealed record DictionaryAiCoreQualityData(IReadOnlyList<DictionaryAiCoreQualityAssessment> CandidateAssessments);
public sealed record DictionaryAiCoreQualityResult(string SchemaVersion, string Stage, string Status,
    DictionaryAiCoreQualityData? Data, IReadOnlyList<JsonElement> CorrectionProposals, string? ReasonCode);

public interface IDictionaryAiCoreQualityJournal
{
    Task RecordCoreQualityAsync(DictionaryAiStageWork work, object candidate,
        DictionaryAiCoreQualityResult? verification, CancellationToken cancellationToken);
}

public sealed class DictionaryAiCoreQualityApproval
{
    internal DictionaryAiCoreQualityApproval(string binding, string candidate, string verification)
    { Binding = binding; Candidate = candidate; Verification = verification; }
    internal string Binding { get; }
    internal string Candidate { get; }
    internal string Verification { get; }
}

public sealed class DictionaryAiCoreQualityContract
{
    public const string SchemaVersion = "lexiloop-ai-core-quality-v1";
    public const string PromptVersion = "lexiloop-openai-core-quality-prompt-v1";
    public const string LimitsVersion = "lexiloop-ai-core-quality-limits-v1";
    public const int MaximumEvidenceBytes = 65536;
    public static readonly IReadOnlyList<string> Verdicts = Array.AsReadOnly(new[] { "pass", "review", "reject", "uncertain" });
    public static readonly IReadOnlyList<string> Reasons = Array.AsReadOnly(new[]
        { "wrong_language", "unsupported_meaning", "duplicate_content", "ownership_ambiguity", "translation_mismatch", "insufficient_evidence" });
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DictionaryAiComponentContractGuard Guard = new(
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262144), ["de", "en"], ["verb"]);

    public static bool Required(object candidate) => candidate switch
    {
        DictionaryCoreCoverageDiagnosticResult result => result.Data is { } data && (data.NewSenses.Count > 0 || data.NewTranslations.Count > 0),
        DictionaryCoreCoverageResult result => result.Data is { } data && (data.NewSenses.Count > 0 || data.NewTranslations.Count > 0),
        DictionaryAiSenseInventoryResult result => result.Data?.NewSenses.Count > 0,
        DictionaryAiTranslationCompletionResult result => result.Data?.NewTranslations.Count > 0,
        _ => false
    };

    public static DictionaryAiCoreQualityRequest Create(DictionaryAiStageWork work, object candidate)
    {
        if (work.Request is DictionaryCoreCoverageRequest coverageRequest && candidate is DictionaryCoreCoverageResult coverageResult)
            new DictionaryCoreCoverageContract().ValidateResult(coverageRequest, coverageResult);
        else DictionaryAiRuntimeValidation.Validate(work, candidate);
        if (!Required(candidate) || work.Scope.Stage is not ("sense_inventory" or "translation_completion"))
            throw Reject("invalid_request");
        var request = JsonSerializer.SerializeToElement(work.Request, work.Request.GetType(), Json);
        var data = request.GetProperty("existingData");
        var refs = new HashSet<string>(StringComparer.Ordinal);
        Collect(data);
        var additions = new List<DictionaryAiCoreQualityItem>();
        string Unique(string prefix)
        {
            for (var index = 1; ; index++) if (refs.Add(prefix + index)) return prefix + index;
        }
        void Sense(string reference, DictionaryAiNewSense sense) =>
            additions.Add(new(reference, "sense", null, sense.DefinitionText, sense.DefinitionLanguage,
                sense.UsageNote, sense.RegisterLabel, sense.DomainLabel, null));
        void Translation(DictionaryAiNewTranslation item) =>
            additions.Add(new(Unique("quality_translation_"), "translation", item.SenseRef,
                item.TranslationText, item.TranslationLanguage, item.UsageNote, item.RegisterLabel, null, item.TargetLookup));
        switch (DictionaryAiIdentityContract.SemanticResult(candidate))
        {
            case DictionaryCoreCoverageResult result:
                foreach (var sense in result.Data!.NewSenses)
                {
                    if (!refs.Add(sense.Reference)) throw Reject("invalid_references");
                    Sense(sense.Reference, sense.Sense);
                }
                foreach (var translation in result.Data.NewTranslations) Translation(translation);
                break;
            case DictionaryAiSenseInventoryResult result:
                foreach (var sense in result.Data!.NewSenses) Sense(Unique("quality_sense_"), sense);
                break;
            case DictionaryAiTranslationCompletionResult result:
                foreach (var translation in result.Data!.NewTranslations) Translation(translation);
                break;
        }
        if (additions.Count is < 1 or > 576 || additions.Count(item => item.Kind == "sense") > 64
            || additions.Count(item => item.Kind == "translation") > 512)
            throw Reject("response_limit");
        var quality = new DictionaryAiCoreQualityRequest(SchemaVersion, work.Scope.Stage, work.Scope.SchemaVersion,
            work.Scope.CompletenessProfileVersion, work.Scope.QueryLanguage, "de", "en", data,
            Array.AsReadOnly(additions.ToArray()));
        EnsureEvidenceBound(quality.Candidates, null);
        new DictionaryAiCoreQualityContract().ValidateRequest(quality);
        return quality;

        void Collect(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
                foreach (var property in value.EnumerateObject())
                {
                    if (property.Name is "reference" or "lexemeRef" && property.Value.ValueKind == JsonValueKind.String)
                        refs.Add(property.Value.GetString()!);
                    Collect(property.Value);
                }
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (var item in value.EnumerateArray()) Collect(item);
        }
    }

    public DictionaryAiCoreQualityResult ReadResponse(DictionaryAiCoreQualityRequest request, string payload)
    {
        var result = Guard.ReadJson<DictionaryAiCoreQualityResult>(payload);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateRequest(DictionaryAiCoreQualityRequest request)
    {
        if (request is null || request.SchemaVersion != SchemaVersion || request.LearningLanguage != "de"
            || request.ReferenceLanguage != "en" || request.QueryLanguage is not ("de" or "en")
            || request.CompletenessProfileVersion != "de-verb-v1"
            || request.Stage is not ("sense_inventory" or "translation_completion")
            || request.ExistingData.ValueKind != JsonValueKind.Object
            || !request.ExistingData.TryGetProperty("lemma", out var lemma) || !Guard.IsText(lemma.GetString())
            || request.ExistingData.GetProperty("partOfSpeechCode").GetString() != "verb"
            || request.Candidates is null || request.Candidates.Count is < 1 or > 576)
            throw Reject("invalid_request");
        var parents = request.Stage == "sense_inventory"
            ? new[] { DictionaryAiEnrichmentContract.SenseInventorySchemaVersion,
                DictionaryAiIdentityContract.Schema("sense_inventory"), DictionaryCoreCoverageContract.SchemaVersion,
                DictionaryAiIdentityContract.CoverageSchema, DictionaryCoreCoverageDiagnosticsContract.SchemaVersion }
            : new[] { DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion,
                DictionaryAiIdentityContract.Schema("translation_completion") };
        if (!parents.Contains(request.ParentSchemaVersion)) throw Reject("invalid_request");
        var references = new HashSet<string>(StringComparer.Ordinal);
        var senses = request.ExistingData.GetProperty("senses").EnumerateArray()
            .Select(item => item.GetProperty("reference").GetString()!).ToHashSet(StringComparer.Ordinal);
        foreach (var item in request.Candidates)
        {
            if (item is null || !DictionaryAiComponentContractGuard.IsReference(item.Reference)
                || !references.Add(item.Reference) || !Guard.IsText(item.Text)
                || !Guard.IsOptionalText(item.UsageNote) || !Guard.IsOptionalText(item.RegisterLabel)
                || !Guard.IsOptionalText(item.DomainLabel)
                || item.Kind == "sense" && (item.Language != "de" || item.ParentSenseRef is not null || item.TargetLookup is not null)
                || item.Kind == "translation" && (item.Language != "en" || item.ParentSenseRef is null)
                || item.Kind is not ("sense" or "translation")) throw Reject("invalid_request");
            if (item.Kind == "sense") senses.Add(item.Reference);
        }
        if (request.Candidates.Count(item => item.Kind == "sense") > 64
            || request.Candidates.Count(item => item.Kind == "translation") > 512
            || request.Candidates.Any(item => item.Kind == "translation" && !senses.Contains(item.ParentSenseRef!)))
            throw Reject("invalid_references");
        EnsureEvidenceBound(request.Candidates, null);
    }

    public void ValidateResult(DictionaryAiCoreQualityRequest request, DictionaryAiCoreQualityResult result)
    {
        ValidateRequest(request);
        if (request is null || request.SchemaVersion != SchemaVersion || result is null
            || result.SchemaVersion != SchemaVersion || result.Stage != request.Stage
            || result.CorrectionProposals is null || result.CorrectionProposals.Count != 0)
            throw Reject("invalid_response");
        if (result.Status != "completed")
        {
            if (result.Data is not null || result.ReasonCode != (result.Status switch
                { "uncertain" => "insufficient_confidence", "refused" => "provider_refusal", _ => null })
                || result.Status is not ("uncertain" or "refused")) throw Reject("invalid_response");
            return;
        }
        if (result.ReasonCode is not null || result.Data?.CandidateAssessments is not { } assessments
            || assessments.Count != request.Candidates.Count || assessments.Count > 576)
            throw Reject("incomplete_assessment");
        var known = request.Candidates.Select(item => item.Reference).ToHashSet(StringComparer.Ordinal);
        foreach (var item in assessments)
        {
            if (item is null || !known.Remove(item.Reference) || !Verdicts.Contains(item.Verdict)
                || item.ReasonCodes is null || item.ReasonCodes.Count > 6
                || item.ReasonCodes.Any(reason => !Reasons.Contains(reason))
                || item.ReasonCodes.Distinct(StringComparer.Ordinal).Count() != item.ReasonCodes.Count)
                throw Reject("invalid_references");
            if (item.Verdict == "pass")
            {
                if (item.ReasonCodes.Count != 0 || item.Summary is not null) throw Reject("invalid_response");
            }
            else if (item.ReasonCodes.Count == 0 || !Guard.IsText(item.Summary) || item.Summary!.Length > 512)
                throw Reject("invalid_response");
        }
        if (known.Count != 0) throw Reject("incomplete_assessment");
        EnsureEvidenceBound(request.Candidates, result);
    }

    public static bool Passed(DictionaryAiCoreQualityResult result) =>
        result.Status == "completed" && result.Data is not null
            && result.Data.CandidateAssessments.All(item => item.Verdict == "pass");

    internal static DictionaryAiCoreQualityApproval Approve(DictionaryAiStageWork work, object candidate,
        DictionaryAiCoreQualityResult verification, string? expectedCandidate, string? expectedRequest)
    {
        if (expectedCandidate is not null && expectedCandidate != Payload(candidate)
            || expectedRequest is not null && expectedRequest != Payload(work.Request))
            throw new DictionaryAiProviderException("context_changed");
        var request = Create(work, candidate);
        new DictionaryAiCoreQualityContract().ValidateResult(request, verification);
        if (!Passed(verification)) throw new DictionaryAiProviderException("no_supported_result");
        return new(Binding(work), Payload(candidate), Payload(verification));
    }

    public static void RequireApproval(DictionaryAiStageWork work, object candidate)
    {
        if (!Required(candidate)) return;
        var proof = work.CoreQualityApproval ?? throw new DictionaryAiProviderException("no_supported_result");
        if (proof.Binding != Binding(work) || proof.Candidate != Payload(candidate))
            throw new DictionaryAiProviderException("context_changed");
    }

    public static string Payload(object value) => JsonSerializer.Serialize(value, value.GetType(), Json);

    public static object FreezeForPersistence(DictionaryAiStageWork work, object candidate)
    {
        RequireApproval(work, candidate);
        if (!Required(candidate)) return candidate;
        var frozen = JsonSerializer.Deserialize(Payload(candidate), candidate.GetType(), Json)
            ?? throw new DictionaryAiProviderException("invalid_candidate");
        RequireApproval(work, frozen);
        return frozen;
    }

    public static void RequireRecordedApproval(DictionaryAiStageWork work, object candidate, string verification)
    {
        RequireApproval(work, candidate);
        var request = Create(work, candidate);
        var result = new DictionaryAiCoreQualityContract().ReadResponse(request, verification);
        if (!Passed(result) || work.CoreQualityApproval!.Verification != Payload(result))
            throw new DictionaryAiProviderException("no_supported_result");
    }

    private static string Binding(DictionaryAiStageWork work) => JsonSerializer.Serialize(new
    { work.Scope, work.Permit.WorkItemId, work.Permit.LeaseToken, work.Permit.DeadlineUtc, Request = Payload(work.Request) }, Json);

    private static void EnsureEvidenceBound(object additions, object? result)
    {
        if (Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new { additions, result }, Json)) > MaximumEvidenceBytes)
            throw Reject("response_limit");
    }

    private static DictionaryAiContractException Reject(string code) => new(code);
}

