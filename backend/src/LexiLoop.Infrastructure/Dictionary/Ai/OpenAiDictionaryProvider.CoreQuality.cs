using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider
{
    private async Task VerifyCoreCandidateAsync(DictionaryAiStageWork work, object candidate, CancellationToken token)
    {
        if (!DictionaryAiCoreQualityContract.Required(candidate)) return;
        var prior = Usage.Where(item => item.WorkItemId == work.Permit.WorkItemId).ToArray();
        if (prior.Length != 1 || !prior[0].IsSettled)
            throw new DictionaryAiProviderException("no_supported_result");
        var request = DictionaryAiCoreQualityContract.Create(work, candidate);
        var frozenCandidate = DictionaryAiCoreQualityContract.Payload(candidate);
        var frozenRequest = DictionaryAiCoreQualityContract.Payload(work.Request);
        var evidence = authorizers.Single() as IDictionaryAiCoreQualityJournal;
        if (evidence is not null) await evidence.RecordCoreQualityAsync(work, candidate, null, token);
        RequireUnchanged();
        var verification = await ExecuteAsync<DictionaryAiCoreQualityResult, DictionaryAiCoreQualityResult>(
            request, work.Scope, payload => new DictionaryAiCoreQualityContract().ReadResponse(request, payload),
            token, true, DictionaryAiCoreQualityContract.SchemaVersion, false);
        RequireUnchanged();
        if (evidence is not null) await evidence.RecordCoreQualityAsync(work, candidate, verification, token);
        work.ApproveCoreQuality(candidate, verification, frozenCandidate, frozenRequest);

        void RequireUnchanged()
        {
            if (frozenCandidate != DictionaryAiCoreQualityContract.Payload(candidate)
                || frozenRequest != DictionaryAiCoreQualityContract.Payload(work.Request))
                throw new DictionaryAiProviderException("context_changed");
        }
    }
}

