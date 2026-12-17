using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider
{
    public Task<DictionaryAiStageOutcome> ExecuteForReviewAsync(
        DictionaryAiStageWork work, CancellationToken cancellationToken)
    {
        new DictionaryCorrectionContract().ValidateRequest(work);
        if (work.Scope.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
            return ExecuteReviewAsync<DictionaryCoreCoverageDiagnosticResult>(work, cancellationToken);
        var request = work.Request is DictionaryAiIdentityStageRequest identity ? identity.LegacyRequest : work.Request;
        return request switch
        {
            DictionaryAiSenseInventoryRequest => ExecuteReviewAsync<DictionaryAiSenseInventoryResult>(work, cancellationToken),
            DictionaryAiTranslationCompletionRequest => ExecuteReviewAsync<DictionaryAiTranslationCompletionResult>(work, cancellationToken),
            DictionaryAiGrammarRequest => ExecuteReviewAsync<DictionaryAiGrammarResult>(work, cancellationToken),
            DictionaryAiLexicalRelationsRequest => ExecuteReviewAsync<DictionaryAiLexicalRelationsResult>(work, cancellationToken),
            DictionaryAiPronunciationRequest => ExecuteReviewAsync<DictionaryAiPronunciationResult>(work, cancellationToken),
            DictionaryCoreCoverageRequest => ExecuteReviewAsync<DictionaryCoreCoverageResult>(work, cancellationToken),
            _ => throw OpenAiDictionaryPolicy.Reject("unsupported_stage")
        };
    }

    private async Task<DictionaryAiStageOutcome> ExecuteReviewAsync<TWire>(
        DictionaryAiStageWork work, CancellationToken cancellationToken)
    {
        var captureId = Guid.NewGuid();
        var provenance = new DictionaryCorrectionProvenance("openai", OpenAiDictionaryPolicy.ModelFor(work.Scope.SchemaVersion, models: models).Model, null,
            OpenAiDictionaryPolicy.Prompt(work.Scope.SchemaVersion, models), OpenAiDictionaryPolicy.Limits(work.Scope.SchemaVersion));
        var outcome = await ExecuteAsync<TWire, DictionaryAiStageOutcome>(work.Request, work.Scope,
            payload => ReadReviewOutcome(work, payload, provenance, captureId),
            cancellationToken, true);
        if (outcome is DictionaryAiAcceptedStage accepted)
            await VerifyCoreCandidateAsync(work, accepted.Result, cancellationToken);
        return outcome;
    }

    private static DictionaryAiStageOutcome ReadReviewOutcome(DictionaryAiStageWork work, string payload,
        DictionaryCorrectionProvenance provenance, Guid captureId)
    {
        var outcome = new DictionaryCorrectionContract().ReadResponse(work, payload, provenance, captureId);
        var details = outcome switch
        {
            DictionaryAiRejectedStage rejected => rejected.FailureDetails,
            DictionaryAiUncertaintyReviewRequired uncertainty => uncertainty.FailureDetails,
            _ => null
        };
        if (details is not null)
        {
            try
            {
                if (Diagnostics.IsEnabled("CoverageAssessmentUncertain"))
                    Diagnostics.Write("CoverageAssessmentUncertain", new
                    {
                        work.Scope.Stage, work.Scope.SchemaVersion, work.Permit.WorkItemId,
                        ReasonCode = "insufficient_confidence", FailureDetails = details
                    });
            }
            catch (Exception) { }
        }
        return outcome;
    }
}
