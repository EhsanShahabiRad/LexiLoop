using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider : IDictionaryLazyProvider
{
    public async Task<object> ExecuteLazyAsync(DictionaryAiStageWork work, CancellationToken token)
    {
        DictionaryLazyContract.ValidateRequest(work.Request);
        if (work.Request is DictionarySenseDetailsV2Request)
        {
            var provenance = new DictionaryCorrectionProvenance("openai",OpenAiDictionaryPolicy.ModelFor(work.Scope.SchemaVersion, models: models).Model,null,
                OpenAiDictionaryPolicy.Prompt(work.Scope.SchemaVersion, models),OpenAiDictionaryPolicy.Limits(work.Scope.SchemaVersion));
            var outcome = work.Request is DictionarySenseDetailsV3Request
                ? await ExecuteAsync<DictionarySenseDetailsV3Result,DictionaryAiStageOutcome>(work.Request,work.Scope,
                    payload=>DictionaryLazyContract.ReadTranslationReview(work,payload,provenance,Guid.NewGuid()),token,true)
                : await ExecuteAsync<DictionarySenseDetailsV2Result,DictionaryAiStageOutcome>(work.Request,work.Scope,
                    payload=>DictionaryLazyContract.ReadReferenceReview(work,payload,provenance,Guid.NewGuid()),token,true);
            if(outcome is DictionaryAiAcceptedStage accepted) await VerifyCoreCandidateAsync(work,accepted.Result,token);
            return outcome;
        }
        if (work.Request is DictionarySenseDetailsRequest or DictionaryVerbGrammarSectionRequest)
        {
            var provenance = new DictionaryCorrectionProvenance("openai",OpenAiDictionaryPolicy.ModelFor(work.Scope.SchemaVersion, models: models).Model,null,
                OpenAiDictionaryPolicy.Prompt(work.Scope.SchemaVersion, models),OpenAiDictionaryPolicy.Limits(work.Scope.SchemaVersion));
            var captureId = Guid.NewGuid();
            return work.Request is DictionarySenseDetailsRequest
                ? await ExecuteAsync<DictionarySenseDetailsResult,DictionaryAiStageOutcome>(work.Request,work.Scope,
                    payload=>DictionaryLazyContract.ReadReview(work,payload,provenance,captureId),token,true)
                : await ExecuteAsync<DictionaryVerbGrammarSectionResult,DictionaryAiStageOutcome>(work.Request,work.Scope,
                    payload=>DictionaryLazyContract.ReadReview(work,payload,provenance,captureId),token,true);
        }
        object candidate = work.Request switch
        {
            DictionaryVerbResolutionRequest => await ExecuteAsync<DictionaryVerbResolutionResult>(work.Request, work.Scope,
                payload => DictionaryLazyContract.Read<DictionaryVerbResolutionResult>(payload), token),
            DictionaryVerbCoreV3Request => await ExecuteAsync<DictionaryVerbCoreV3Result>(work.Request,work.Scope,
                payload => DictionaryLazyContract.Read<DictionaryVerbCoreV3Result>(payload), token),
            DictionaryVerbCoreV2Request => await ExecuteAsync<DictionaryVerbCoreV2Result>(work.Request, work.Scope,
                payload => DictionaryLazyContract.Read<DictionaryVerbCoreV2Result>(payload), token),
            DictionaryVerbCoreRequest => await ExecuteAsync<DictionaryVerbCoreResult>(work.Request, work.Scope,
                payload => DictionaryLazyContract.Read<DictionaryVerbCoreResult>(payload), token),
            DictionarySenseDetailsRequest => await ExecuteAsync<DictionarySenseDetailsResult>(work.Request, work.Scope,
                payload => DictionaryLazyContract.Read<DictionarySenseDetailsResult>(payload), token),
            DictionaryVerbGrammarSectionRequest => await ExecuteAsync<DictionaryVerbGrammarSectionResult>(work.Request, work.Scope,
                payload => DictionaryLazyContract.Read<DictionaryVerbGrammarSectionResult>(payload), token),
            _ => throw new DictionaryAiProviderException("unsupported_schema")
        };
        var phase = "validate_lazy_candidate";
        try
        {
            DictionaryAiRuntimeValidation.Validate(work, candidate);
            phase = "verify_core_candidate";
            await VerifyCoreCandidateAsync(work, candidate, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var calls = Usage.Where(item => item.WorkItemId == work.Permit.WorkItemId).ToArray();
            ReportGenerationFailure(work.Scope.Stage, phase, calls.Length > 0 && calls.All(item => item.IsSettled),
                work.Permit.WorkItemId, runBudget?.RunId, exception, work.Scope.SchemaVersion);
            throw;
        }
        return candidate;
    }
}
