using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider
{
    private async Task VerifyCoreCandidateAsync(DictionaryAiStageWork work, object candidate, CancellationToken token)
    {
        if (!DictionaryAiCoreQualityContract.Required(work,candidate)) return;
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
            token, true, request.SchemaVersion, false);
        RequireUnchanged();
        if (evidence is not null) await evidence.RecordCoreQualityAsync(work, candidate, verification, token);
        if (!DictionaryAiCoreQualityContract.Passed(verification))
        {
            try
            {
                var assessments = verification.Data?.CandidateAssessments;
                // Only validated vocabulary and counts go to the console; text and reviewer summaries stay private.
                var reasons = assessments?.SelectMany(item => item.ReasonCodes).Distinct().Order().ToArray() ?? [];
                logger?.LogWarning("Dictionary AI quality requires review: Schema={SchemaVersion}, WorkItemId={WorkItemId}, "
                    + "Acceptance={Acceptance}, "
                    + "Status={Status}, Passed={Passed}, Review={Review}, Rejected={Rejected}, Uncertain={Uncertain}, Reasons={Reasons}",
                    work.Scope.SchemaVersion, work.Permit.WorkItemId,
                    DictionaryAiCoreQualityContract.AcceptanceState(work, candidate, verification), verification.Status,
                    assessments?.Count(item => item.Verdict == "pass") ?? 0,
                    assessments?.Count(item => item.Verdict == "review") ?? 0,
                    assessments?.Count(item => item.Verdict == "reject") ?? 0,
                    assessments?.Count(item => item.Verdict == "uncertain") ?? 0, string.Join(",", reasons));
            }
            catch { }
        }
        work.ApproveCoreQuality(candidate, verification, frozenCandidate, frozenRequest);

        void RequireUnchanged()
        {
            if (frozenCandidate != DictionaryAiCoreQualityContract.Payload(candidate)
                || frozenRequest != DictionaryAiCoreQualityContract.Payload(work.Request))
                throw new DictionaryAiProviderException("context_changed");
        }
    }
}

