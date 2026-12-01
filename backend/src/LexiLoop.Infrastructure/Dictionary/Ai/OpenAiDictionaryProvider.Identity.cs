using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider
{
    private readonly DictionaryAiIdentityContract identityContract = new();

    public Task<DictionaryAiIdentityQueryResult> ResolveAsync(
        DictionaryAiIdentityQueryRequest request, CancellationToken cancellationToken = default)
    {
        identityContract.ValidateRequest(request);
        return ExecuteAsync<DictionaryAiIdentityQueryResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage, null),
            payload => identityContract.ReadResponse(request, payload), cancellationToken);
    }

    public async Task<object> ExecuteAsync(DictionaryAiIdentityStageRequest request,
        CancellationToken cancellationToken = default)
    {
        identityContract.ValidateRequest(request);
        var scope = new DictionaryAiWorkScope(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
            request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage, request.LexemeRef);
        if (request.SchemaVersion == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
            return await ExecuteAsync<DictionaryCoreCoverageDiagnosticResult>(request, scope,
                payload => (DictionaryCoreCoverageDiagnosticResult)identityContract.ReadResponse(request, payload), cancellationToken);
        return request.LegacyRequest switch
        {
            DictionaryAiSenseInventoryRequest => await ExecuteAsync<DictionaryAiSenseInventoryResult>(request, scope,
                payload => (DictionaryAiSenseInventoryResult)identityContract.ReadResponse(request, payload), cancellationToken),
            DictionaryAiTranslationCompletionRequest => await ExecuteAsync<DictionaryAiTranslationCompletionResult>(request, scope,
                payload => (DictionaryAiTranslationCompletionResult)identityContract.ReadResponse(request, payload), cancellationToken),
            DictionaryAiGrammarRequest => await ExecuteAsync<DictionaryAiGrammarResult>(request, scope,
                payload => (DictionaryAiGrammarResult)identityContract.ReadResponse(request, payload), cancellationToken),
            DictionaryAiLexicalRelationsRequest => await ExecuteAsync<DictionaryAiLexicalRelationsResult>(request, scope,
                payload => (DictionaryAiLexicalRelationsResult)identityContract.ReadResponse(request, payload), cancellationToken),
            DictionaryAiPronunciationRequest => await ExecuteAsync<DictionaryAiPronunciationResult>(request, scope,
                payload => (DictionaryAiPronunciationResult)identityContract.ReadResponse(request, payload), cancellationToken),
            DictionaryCoreCoverageRequest => await ExecuteAsync<DictionaryCoreCoverageResult>(request, scope,
                payload => (DictionaryCoreCoverageResult)identityContract.ReadResponse(request, payload), cancellationToken),
            _ => throw OpenAiDictionaryPolicy.Reject("unsupported_stage")
        };
    }
}

