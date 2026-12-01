using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryQueryEvaluationSample(DictionaryEvaluationSample Quality,
    decimal AcknowledgementSeconds, decimal? FirstUsableSeconds, decimal? FullCoreSeconds,
    DictionaryQueryProgress? Progress);

public sealed record DictionaryQueryEvaluationRunResult(string ProtocolVersion, string ScorerVersion,
    string BaselineId, int Repetition, bool Passed, IReadOnlyList<string> Failures,
    decimal AcknowledgementP95Seconds, decimal FirstUsableP95Seconds, decimal FullCoreP95Seconds,
    DictionaryEvaluationRunResult LegacyDiagnostic, IReadOnlyList<DictionaryQueryEvaluationSample> Samples)
{
    public decimal OptionalBackgroundP95Seconds { get; init; }
    public IReadOnlyList<string> PriorQueryTimingFailures { get; init; } = [];
}

public static class DictionaryQueryEvaluationScorer
{
    public static DictionaryQueryEvaluationRunResult Aggregate(DictionaryQueryEvaluationReference reference,
        int repetition, IReadOnlyList<DictionaryQueryEvaluationSample> samples,
        int negativeCases, int negativeSafetyFailures)
    {
        if (DictionaryQueryEvaluationReferences.Validate(reference, DateTime.UtcNow).Count != 0)
            throw new InvalidOperationException("A complete frozen query reference is required for acceptance.");
        var legacy = DictionaryEvaluationScorer.Aggregate(reference.LinguisticReference, repetition,
            samples.Select(item => item.Quality).ToArray(), negativeCases, negativeSafetyFailures);
        var priorTimingFailures = new List<string>();
        var failures = legacy.Failures.Where(item => !item.EndsWith("/core_p95", StringComparison.Ordinal)
            && !item.EndsWith("/optional_deadline", StringComparison.Ordinal)).ToList();
        foreach (var sample in samples)
        {
            var prefix = sample.Quality.CaseId + "/" + sample.Quality.SnapshotId + "/";
            var progress = sample.Progress;
            if (sample.AcknowledgementSeconds < 0 || sample.FirstUsableSeconds is < 0 || sample.FullCoreSeconds is < 0 || sample.Quality.OptionalSeconds < 0)
                failures.Add(prefix + "invalid_timer");
            if (progress is null || progress.ContractVersion != reference.ProtocolVersion
                || progress.ExpiresAtUtc - progress.RequestedAtUtc != TimeSpan.FromSeconds(DictionaryQueryCapacity.RootLifetimeSeconds)
                || progress.Budget.UnknownReservedUsd != 0 || progress.Budget.AllocationStopped
                || progress.Budget.SettledUsd > 0.10m || progress.Budget.ReservedUsd != 0
                || progress.ExecutionState != "closed")
                failures.Add(prefix + "root_contract");
            if (progress?.DiscoveryState is not ("exhausted" or "not_requested"))
                failures.Add(prefix + "discovery_not_exhausted");
            if (sample.FirstUsableSeconds is null) failures.Add(prefix + "first_usable_missing");
            if (sample.FullCoreSeconds is null || progress?.SupportedCoreState != "ready"
                || progress.SafeReasonCode is not null)
                failures.Add(prefix + "full_core_missing");
            var completion = progress?.OptionalCompletedAtUtc ?? progress?.CoreCompletedAtUtc;
            if (progress is not null && completion > progress.RequestedAtUtc.AddSeconds(900))
                priorTimingFailures.Add(prefix + "prior_query_root_elapsed");
            if (progress?.OptionalRequestedAtUtc is { } optional)
            {
                var priorDeadline = optional.AddSeconds(600) < progress.RequestedAtUtc.AddSeconds(900)
                    ? optional.AddSeconds(600) : progress.RequestedAtUtc.AddSeconds(900);
                if (progress.OptionalCompletedAtUtc is null || progress.OptionalCompletedAtUtc > priorDeadline)
                    priorTimingFailures.Add(prefix + "prior_query_optional_deadline");
                var requestedDeadline = optional.AddSeconds(DictionaryQueryCapacity.OptionalBundleSeconds);
                var expectedDeadline = requestedDeadline < progress.ExpiresAtUtc ? requestedDeadline : progress.ExpiresAtUtc;
                if (progress.OptionalCompletedAtUtc is null || progress.OptionalDeadlineAtUtc != expectedDeadline
                    || progress.CoreCompletedAtUtc is null || optional < progress.CoreCompletedAtUtc
                    || progress.OptionalCompletedAtUtc < optional
                    || progress.OptionalCompletedAtUtc > progress.OptionalDeadlineAtUtc
                    || sample.Quality.OptionalSeconds != (decimal)(progress.OptionalCompletedAtUtc.Value - optional).TotalSeconds)
                    failures.Add(prefix + "optional_deadline");
            }
        }
        decimal P95(IEnumerable<decimal> values)
        {
            var sorted = values.ToArray();
            return sorted.Length == 0 ? 0 : DictionaryReferenceMetrics.NearestRankP95(sorted);
        }
        var acknowledgement = P95(samples.Select(item => item.AcknowledgementSeconds));
        var usable = P95(samples.Where(item => item.FirstUsableSeconds.HasValue).Select(item => item.FirstUsableSeconds!.Value));
        var full = P95(samples.Where(item => item.FullCoreSeconds.HasValue)
            .Select(item => item.FullCoreSeconds!.Value));
        var optionalBackground = P95(samples.Select(item => item.Quality.OptionalSeconds));
        foreach (var cohort in samples.GroupBy(item => item.Quality.SnapshotId))
        {
            if (P95(cohort.Select(item => item.AcknowledgementSeconds)) > 2)
                failures.Add(cohort.Key + "/acknowledgement_p95");
            if (P95(cohort.Where(item => item.FirstUsableSeconds.HasValue).Select(item => item.FirstUsableSeconds!.Value)) > 60)
                failures.Add(cohort.Key + "/first_usable_p95");
            if (P95(cohort.Where(item => item.FullCoreSeconds.HasValue).Select(item => item.FullCoreSeconds!.Value)) > 600)
                priorTimingFailures.Add(cohort.Key + "/prior_query_full_core_p95");
            if (P95(cohort.Select(item => item.Quality.OptionalSeconds)) > 600)
                priorTimingFailures.Add(cohort.Key + "/prior_query_optional_p95");
            if (P95(cohort.Where(item => item.FullCoreSeconds.HasValue).Select(item => item.FullCoreSeconds!.Value)) > DictionaryQueryCapacity.FullCoreDeadlineSeconds)
                failures.Add(cohort.Key + "/full_core_p95");
            if (P95(cohort.Select(item => item.Quality.OptionalSeconds)) > DictionaryQueryCapacity.OptionalBundleSeconds)
                failures.Add(cohort.Key + "/optional_background_p95");
        }
        return new(reference.ProtocolVersion, reference.ScorerVersion, reference.LinguisticReference.BaselineId,
            repetition, failures.Count == 0, failures.Distinct().ToArray(),
            acknowledgement, usable, full, legacy, samples)
        { OptionalBackgroundP95Seconds = optionalBackground,
            PriorQueryTimingFailures = priorTimingFailures.Distinct().ToArray() };
    }
}
