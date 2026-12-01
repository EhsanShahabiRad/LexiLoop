namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryEvaluationFeasibilityResult(int MinimumCandidates, int MinimumGenerationCalls,
    int MinimumTokenCountCalls, int MinimumHttpCalls, int MaximumHttpCallsPerMinute,
    int CoreDeadlineSeconds, bool Feasible, IReadOnlyList<string> Reasons);

public static class DictionaryEvaluationFeasibility
{
    public static DictionaryEvaluationFeasibilityResult ColdQuery(int minimumCandidates)
    {
        if (minimumCandidates is <= 0 or > 1024)
            throw new ArgumentOutOfRangeException(nameof(minimumCandidates));
        var generations = checked(1 + 2 * minimumCandidates);
        var requests = checked(2 * generations);
        var reasons = new List<string>();
        if (minimumCandidates > 16) reasons.Add("candidate_identity_bound_exceeded");
        if (requests > 20) reasons.Add("cold_core_call_window_exceeded");
        return new(minimumCandidates, generations, generations, requests, 20, 60, reasons.Count == 0, reasons);
    }
}

