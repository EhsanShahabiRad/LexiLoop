using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiUncertaintyReviewRequired : DictionaryAiStageOutcome
{
    internal DictionaryAiUncertaintyReviewRequired(DictionaryAiStageWork work, Guid captureId,
        DictionaryCoverageFailureDetails details, DictionaryCorrectionProvenance provenance)
    {
        Work = work;
        CaptureId = captureId;
        FailureDetails = details with
        {
            AffectedRefs = Array.AsReadOnly(details.AffectedRefs.ToArray()),
            MissingEvidence = Array.AsReadOnly(details.MissingEvidence.ToArray())
        };
        Provenance = provenance;
    }

    public DictionaryAiStageWork Work { get; }
    public Guid CaptureId { get; }
    public DictionaryCoverageFailureDetails FailureDetails { get; }
    public DictionaryCorrectionProvenance Provenance { get; }
}

public interface IDictionaryUncertaintyCaptureStore
{
    Task<DictionaryCorrectionCaptureResult> CaptureUncertaintyAsync(DictionaryAiStageWork work,
        DictionaryAiUncertaintyReviewRequired review, CancellationToken token);
}

public sealed record DictionaryUncertaintyObservation(string SchemaVersion, string ReasonCode,
    DictionaryCoverageFailureDetails FailureDetails);

public static class DictionaryUncertaintyReviewContract
{
    public const string Version = "lexiloop-uncertainty-review-v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DictionaryAiComponentContractGuard Guard = new(
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262144), ["de", "en"], ["verb"]);

    public static string Payload(DictionaryAiStageWork work, DictionaryCoverageFailureDetails details)
    {
        if (work.LexemeId is null || work.LexemeId == Guid.Empty
            || work.Request is not (DictionarySenseDetailsV2Request or DictionarySenseDetailsRequest or DictionaryVerbGrammarSectionRequest)
                && work.Request is not DictionaryAiIdentityStageRequest { SchemaVersion: DictionaryCoreCoverageDiagnosticsContract.SchemaVersion })
            throw new DictionaryAiContractException("unsupported_stage");
        if (work.Request is DictionaryAiIdentityStageRequest request)
            new DictionaryCoreCoverageDiagnosticsContract().ValidateResult(request,
                new(request.SchemaVersion, request.Stage, "uncertain", null, [], "insufficient_confidence", details), true);
        var payload = JsonSerializer.Serialize(new DictionaryUncertaintyObservation(Version, "insufficient_confidence",
            details with
            {
                AffectedRefs = details.AffectedRefs.Order(StringComparer.Ordinal).ToArray(),
                MissingEvidence = details.MissingEvidence.Order(StringComparer.Ordinal).ToArray()
            }), Json);
        _ = ReadPayload(payload);
        return payload;
    }

    public static bool IsUncertainty(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.TryGetProperty("schemaVersion", out var version)
            && version.ValueKind == JsonValueKind.String && version.GetString() == Version;
    }

    public static DictionaryUncertaintyObservation ReadPayload(string payload)
    {
        if (Encoding.UTF8.GetByteCount(payload) > DictionaryCorrectionContract.MaximumSuggestionBytes)
            throw new DictionaryAiContractException("correction_capture_limit");
        var observation = Guard.ReadJson<DictionaryUncertaintyObservation>(payload);
        var details = observation.FailureDetails;
        if (observation.SchemaVersion != Version || observation.ReasonCode != "insufficient_confidence"
            || details is null || !DictionaryCoreCoverageDiagnosticsContract.Categories.Contains(details.Category)
            || details.AffectedRefs is null || details.AffectedRefs.Count is < 1 or > 64
            || details.AffectedRefs.Any(value => value is null || !Regex.IsMatch(value, "^[a-z]+_[1-9][0-9]*$"))
            || details.AffectedRefs.Distinct(StringComparer.Ordinal).Count() != details.AffectedRefs.Count
            || details.MissingEvidence is null || details.MissingEvidence.Count > 8
            || details.MissingEvidence.Any(value => !DictionaryCoreCoverageDiagnosticsContract.EvidenceKinds.Contains(value))
            || details.MissingEvidence.Distinct(StringComparer.Ordinal).Count() != details.MissingEvidence.Count
            || details.Category == "missing_context" && details.MissingEvidence.Count == 0
            || string.IsNullOrWhiteSpace(details.Summary) || details.Summary.Length > 512 || details.Summary.Any(char.IsControl))
            throw new DictionaryAiContractException("invalid_diagnostics");
        return observation;
    }
}
