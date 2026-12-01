using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryQueryEvaluationJob(Guid Id, string Purpose, string Stage, string SchemaVersion,
    string State, string? OwnerRef, DateTime? StartedAtUtc, DateTime? DeadlineAtUtc, DateTime? CompletedAtUtc);

public sealed record DictionaryQueryEvaluationAttempt(Guid Id, Guid JobId, string Kind, int Number, string State,
    string Model, string RatePolicyVersion, DateTime? DispatchedAtUtc, DateTime? SettledAtUtc,
    int ReservedInputTokens, int ReservedOutputTokens, int? InputTokens, int? OutputTokens,
    int? ReasoningTokens, decimal ReservedUsd, decimal? ActualUsd);

public sealed record DictionaryQueryEvaluationMeasuredRun(DictionaryQueryEvaluationRunResult Acceptance,
    IReadOnlyList<DictionaryQueryEvaluationTrace> Traces);

public sealed record DictionaryQueryEvaluationTrace(string CaseId, string SnapshotId, int Tables,
    int CanonicalRows, int PersonalRows, decimal StartupSeconds, decimal PublicPostSeconds,
    int PublicPostStatusCode, string? PublicPostStatus, int ReturnedMatchCount,
    IReadOnlyList<DictionaryQueryEvaluationJob> Jobs, IReadOnlyList<DictionaryQueryEvaluationAttempt> Attempts,
    IReadOnlyList<DictionaryAiProviderUsage> ProviderUsage, IReadOnlyList<string> SafetyFailures)
{
    public static async Task<DictionaryQueryEvaluationTrace> ReadAsync(DictionaryEvaluationDatabase target,
        string caseId, string snapshot, decimal startupSeconds, decimal publicPostSeconds,
        int statusCode, string? status, int returnedMatchCount, CancellationToken token)
    {
        await using var db = new LexiLoopDbContext(target.Options);
        var description = await target.DescribeAsync(caseId, snapshot, token);
        var personal = await target.PersonalRowsAsync(token);
        var jobs = await db.DictionaryQueryJobs.AsNoTracking().ToArrayAsync(token);
        var candidates = await db.DictionaryQueryCandidates.AsNoTracking().ToDictionaryAsync(item => item.Id, token);
        string? Owner(DictionaryQueryJob job) => job.WordLexemeId?.ToString()
            ?? (job.CandidateId is { } candidate && candidates.TryGetValue(candidate, out var value)
                ? (value.WordLexemeId ?? value.Id).ToString() : null);
        var jobRows = jobs.Select(item => new DictionaryQueryEvaluationJob(item.Id, item.Purpose.ToString(),
            Stage(item.Stage), item.SchemaVersion, item.State.ToString(), Owner(item),
            item.StartedAtUtc, item.DeadlineAtUtc, item.CompletedAtUtc)).ToArray();
        var attempts = await db.DictionaryQueryAttempts.AsNoTracking().OrderBy(item => item.CreatedAtUtc).ToArrayAsync(token);
        var attemptRows = attempts.Select(item => new DictionaryQueryEvaluationAttempt(item.Id, item.JobId,
            item.RequestKind.ToString(), item.AttemptNumber, item.State.ToString(), item.ModelCode,
            item.RatePolicyVersion, item.DispatchedAtUtc, item.SettledAtUtc, item.ReservedInputTokens,
            item.ReservedOutputTokens, item.ActualInputTokens ?? item.CountedInputTokens,
            item.ActualOutputTokens, item.ActualReasoningTokens, item.ReservedUsd, item.ActualUsd)).ToArray();
        var usage = attempts.Where(item => item.RequestKind == DictionaryQueryRequestKind.Generation).Select(item =>
        {
            var job = jobs.Single(value => value.Id == item.JobId);
            return ProjectProviderUsage(job, item, Owner(job));
        }).ToArray();
        var failures = new List<string>();
        if (description.Tables != 28) failures.Add("schema_not_28_tables");
        if (personal != 0) failures.Add("personal_state_created");
        if (attempts.Any(item => item.State is DictionaryQueryAttemptState.Unknown
            or DictionaryQueryAttemptState.Dispatching or DictionaryQueryAttemptState.Prepared))
            failures.Add("unsettled_or_unknown_attempt");
        failures.AddRange(ProviderPolicyFailures(attemptRows));
        if (jobs.Any(item => item.State is DictionaryQueryJobState.Pending or DictionaryQueryJobState.InProgress
            or DictionaryQueryJobState.WaitingExternal)) failures.Add("unfinished_job");
        if (jobs.Any(item => item.StartedAtUtc.HasValue && (item.DeadlineAtUtc is null
            || item.CompletedAtUtc is null || item.CompletedAtUtc > item.DeadlineAtUtc
            || item.DeadlineAtUtc > item.StartedAtUtc.Value.AddSeconds(
                item.Purpose is DictionaryQueryJobPurpose.Optional or DictionaryQueryJobPurpose.Assessment ? 180 : 60))))
            failures.Add("job_deadline");
        if (usage.Sum(item => item.SettledUsd ?? item.ReservedUsd) > 0.10m) failures.Add("query_cost_limit");
        foreach (var owner in usage.Where(item => item.LexemeRef is not null).GroupBy(item => item.LexemeRef))
        {
            var chain = owner.Concat(usage.Where(item => item.LexemeRef is null)).ToArray();
            if (chain.Sum(item => item.SettledUsd ?? item.ReservedUsd) > 0.05m
                || chain.Sum(item => item.InputTokens ?? 0) > 49152
                || chain.Sum(item => item.OutputTokens ?? 0) > 65536) failures.Add("owner_chain_limit");
        }
        failures.AddRange(PhysicalFailures(attemptRows));
        return new(caseId, snapshot, description.Tables,
            await db.Words.CountAsync(token) + description.Lexemes + description.Senses + description.Translations,
            personal, startupSeconds, publicPostSeconds, statusCode, status, returnedMatchCount, jobRows, attemptRows, usage, failures.Distinct().ToArray());
    }

    public static DictionaryAiProviderUsage ProjectProviderUsage(
        DictionaryQueryJob job, DictionaryQueryAttempt attempt, string? ownerRef)
    {
        var schema = attempt.RatePolicyVersion == DictionaryAiCoreQualityContract.LimitsVersion
            ? DictionaryAiCoreQualityContract.SchemaVersion : job.SchemaVersion;
        return new(job.WorkItemId ?? job.Id, Stage(job.Stage), attempt.ModelCode,
            OpenAiDictionaryPolicy.Prompt(schema), schema, "de-verb-v1", OpenAiDictionaryPolicy.Limits(schema),
            ownerRef, attempt.AttemptNumber, attempt.ActualInputTokens, attempt.ActualOutputTokens,
            attempt.ActualReasoningTokens, attempt.ReservedUsd, attempt.ActualUsd,
            attempt.State == DictionaryQueryAttemptState.Settled);
    }

    public static IReadOnlyList<string> ProviderPolicyFailures(IEnumerable<DictionaryQueryEvaluationAttempt> attempts) =>
        attempts.Any(item => item.Model != OpenAiDictionaryPolicy.Model
            || item.RatePolicyVersion != DictionaryQueryDiscoveryContract.LimitsVersion
                && item.RatePolicyVersion != DictionaryAiCoreQualityContract.LimitsVersion
            || item.RatePolicyVersion == DictionaryAiCoreQualityContract.LimitsVersion && item.Number != 2)
                ? ["provider_policy_changed"] : [];

    public static IReadOnlyList<string> PhysicalFailures(IEnumerable<DictionaryQueryEvaluationAttempt> attempts)
    {
        var dispatched = attempts.Where(item => item.DispatchedAtUtc.HasValue).ToArray();
        var failures = new List<string>();
        foreach (var attempt in dispatched)
        {
            var start = attempt.DispatchedAtUtc!.Value;
            if (dispatched.Count(item => item.DispatchedAtUtc >= start && item.DispatchedAtUtc < start.AddSeconds(60)) > 20)
                failures.Add("physical_call_window");
            if (dispatched.Count(item => item.DispatchedAtUtc <= start
                && (item.SettledAtUtc is null || item.SettledAtUtc > start)) > 2)
                failures.Add("physical_call_concurrency");
        }
        return failures.Distinct().ToArray();
    }

    private static string Stage(DictionaryAiStage stage) => stage switch
    {
        DictionaryAiStage.QueryResolution => "query_resolution", DictionaryAiStage.SenseInventory => "sense_inventory",
        DictionaryAiStage.TranslationCompletion => "translation_completion", DictionaryAiStage.GrammarMorphology => "grammar_morphology",
        DictionaryAiStage.LexicalRelations => "lexical_relations", DictionaryAiStage.Pronunciation => "pronunciation",
        _ => throw new InvalidOperationException("Unknown query job stage.")
    };
}
