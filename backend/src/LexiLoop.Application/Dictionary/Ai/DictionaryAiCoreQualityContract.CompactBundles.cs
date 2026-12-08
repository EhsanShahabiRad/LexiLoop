namespace LexiLoop.Application.Dictionary.Ai;

public sealed partial class DictionaryAiCoreQualityContract
{
    public const string CompactBundlePolicy = "compact-core-sense-bundles-v1";

    private sealed record CompactBundle(string OwnerReference, string SenseReference, IReadOnlyList<string> References);

    public static string AcceptanceState(DictionaryAiStageWork work, object candidate, DictionaryAiCoreQualityResult verification)
    {
        var request = Create(work, candidate);
        new DictionaryAiCoreQualityContract().ValidateResult(request, verification);
        if (DictionaryLazyContract.IsReferenceDefinition(work.Scope.SchemaVersion)) return ReferenceAcceptance(work,candidate,verification);
        if (Passed(verification)) return "passed";
        if (work.Request is DictionaryVerbOwnerResolutionRequest && candidate is DictionaryVerbResolutionResult mapping)
            return SelectOwnerMappings(mapping, verification).Data!.Candidates.Count > 0 ? "partial" : "review";
        return work.Request is DictionaryVerbCoreRequest && candidate is DictionaryVerbCoreResult core
            && SelectCompactBundles(work, core, verification).Data!.Candidates.Count > 0 ? "partial" : "review";
    }

    public static DictionaryVerbResolutionResult ApprovedOwnerMappings(DictionaryAiStageWork work, DictionaryVerbResolutionResult original)
    {
        RequireApproval(work, original);
        if (work.Request is not DictionaryVerbOwnerResolutionRequest) return original;
        var verification = new DictionaryAiCoreQualityContract().ReadResponse(Create(work, original), work.CoreQualityApproval!.Verification);
        return SelectOwnerMappings(original, verification);
    }

    private static DictionaryVerbResolutionResult SelectOwnerMappings(DictionaryVerbResolutionResult original, DictionaryAiCoreQualityResult verification)
    {
        var passed = verification.Data?.CandidateAssessments.Where(a => a.Verdict == "pass").Select(a => a.Reference).ToHashSet(StringComparer.Ordinal) ?? [];
        return original with { Data = original.Data! with { Candidates = original.Data!.Candidates.Where(c => passed.Contains(c.Reference)).ToArray() } };
    }

    // Keep approval bound to the FULL original candidate and verdicts. Only persistence receives this projection.
    public static DictionaryVerbCoreResult ApprovedCompactCore(DictionaryAiStageWork work, DictionaryVerbCoreResult original)
    {
        RequireApproval(work, original);
        var request = Create(work, original);
        var verification = new DictionaryAiCoreQualityContract().ReadResponse(request, work.CoreQualityApproval!.Verification);
        return SelectCompactBundles(work, original, verification);
    }

    private static DictionaryVerbCoreResult SelectCompactBundles(DictionaryAiStageWork work, DictionaryVerbCoreResult original,
        DictionaryAiCoreQualityResult verification)
    {
        var bundles = new List<CompactBundle>();
        CreateCompactQuality(work, (DictionaryVerbCoreRequest)work.Request, original, bundles);
        var verdicts = verification.Data?.CandidateAssessments.ToDictionary(item => item.Reference, item => item.Verdict,
            StringComparer.Ordinal);
        var accepted = bundles.Where(bundle => verification.Status == "completed" && verdicts is not null
            && bundle.References.All(reference => verdicts.TryGetValue(reference, out var verdict) && verdict == "pass"))
            .Select(bundle => (bundle.OwnerReference, bundle.SenseReference)).ToHashSet();
        return original with
        {
            Data = original.Data! with
            {
                Candidates = original.Data!.Candidates.Select(owner => owner with
                {
                    Senses = owner.Senses.Where(sense => accepted.Contains((owner.Reference, sense.Reference))).ToArray()
                }).Where(owner => owner.Senses.Count > 0).ToArray()
            }
        };
    }
}
