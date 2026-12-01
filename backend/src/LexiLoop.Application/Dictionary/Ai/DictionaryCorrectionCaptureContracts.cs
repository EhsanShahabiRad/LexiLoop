namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryCorrectionProvenance(
    string ProviderId, string ConfiguredModel, string? ReturnedModel, string PromptVersion, string LimitsVersion);

public abstract class DictionaryAiStageOutcome
{
    private protected DictionaryAiStageOutcome() { }
}

public sealed class DictionaryAiAcceptedStage : DictionaryAiStageOutcome
{
    internal DictionaryAiAcceptedStage(object result) => Result = result;
    public object Result { get; }
}

public sealed class DictionaryAiReviewRequired : DictionaryAiStageOutcome
{
    internal DictionaryAiReviewRequired(DictionaryAiStageWork work, Guid captureId,
        IReadOnlyList<DictionaryAiCorrectionProposal> suggestions, DictionaryCorrectionProvenance provenance)
    {
        Work = work;
        CaptureId = captureId;
        Suggestions = Array.AsReadOnly(suggestions.ToArray());
        Provenance = provenance;
    }

    public DictionaryAiStageWork Work { get; }
    public Guid CaptureId { get; }
    public IReadOnlyList<DictionaryAiCorrectionProposal> Suggestions { get; }
    public DictionaryCorrectionProvenance Provenance { get; }
}

public sealed class DictionaryAiRejectedStage : DictionaryAiStageOutcome
{
    internal DictionaryAiRejectedStage(string reasonCode, DictionaryCoverageFailureDetails? failureDetails = null)
    {
        ReasonCode = reasonCode;
        FailureDetails = failureDetails;
    }
    public string ReasonCode { get; }
    public DictionaryCoverageFailureDetails? FailureDetails { get; }
}

public sealed record DictionaryCorrectionCaptureResult(string Status, Guid? ProposalId = null, Guid? RevisionId = null);

public interface IDictionaryCorrectionCaptureStore
{
    Task<DictionaryCorrectionCaptureResult> CaptureAsync(
        DictionaryAiStageWork work, DictionaryAiReviewRequired review, CancellationToken cancellationToken);
}

public interface IDictionaryAiReviewProvider
{
    Task<DictionaryAiStageOutcome> ExecuteForReviewAsync(
        DictionaryAiStageWork work, CancellationToken cancellationToken);
}

public static class DictionaryCorrectionExecution
{
    public static async Task<object> UnwrapAsync(DictionaryAiStageWork work, DictionaryAiStageOutcome outcome,
        IDictionaryAiRuntimeStore runtime, CancellationToken cancellationToken)
    {
        if (outcome is DictionaryAiAcceptedStage accepted) return accepted.Result;
        if (outcome is DictionaryAiRejectedStage rejected)
            throw new DictionaryAiProviderException(rejected.ReasonCode) { FailureDetails = rejected.FailureDetails };
        if (outcome is DictionaryAiUncertaintyReviewRequired uncertainty)
        {
            if (!ReferenceEquals(uncertainty.Work, work) || runtime is not IDictionaryUncertaintyCaptureStore uncertaintyStore)
                throw new DictionaryAiProviderException("persistence_unavailable") { FailureDetails = uncertainty.FailureDetails };
            var captured = await uncertaintyStore.CaptureUncertaintyAsync(work, uncertainty, cancellationToken);
            throw new DictionaryAiProviderException(captured.Status switch
            {
                "stored" or "duplicate" => "correction_required",
                "stale_context" => "context_changed",
                "capacity_exhausted" => "retention_capacity",
                _ => "persistence_unavailable"
            }) { FailureDetails = uncertainty.FailureDetails };
        }
        if (outcome is not DictionaryAiReviewRequired review || !ReferenceEquals(review.Work, work)
            || runtime is not IDictionaryCorrectionCaptureStore capture)
            throw new DictionaryAiProviderException("correction_capture_unavailable");

        var result = await capture.CaptureAsync(work, review, cancellationToken);
        throw new DictionaryAiProviderException(CaptureReason(result.Status));
    }

    private static string CaptureReason(string status) => status switch
    {
        "stored" or "duplicate" => "correction_required",
        "stale_context" => "correction_context_stale",
        "capacity_exhausted" => "correction_queue_full",
        _ => "correction_capture_unavailable"
    };
}
