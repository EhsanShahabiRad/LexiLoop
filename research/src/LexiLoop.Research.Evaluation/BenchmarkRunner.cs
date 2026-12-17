using System.Diagnostics;

namespace LexiLoop.Research.Evaluation;

public sealed class BenchmarkRunner(TimeProvider? timeProvider = null, BenchmarkCheckpoint? checkpoint = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    public Task<BenchmarkRun> RunAsync(BenchmarkPlan plan, IBenchmarkTrialFactory factory,
        Guid runId, CancellationToken token = default) => RunCoreAsync(plan, factory, runId, null, null, token);

    public Task<BenchmarkRun> RunUnstartedAsync(BenchmarkRun source, IBenchmarkTrialFactory factory,
        Guid runId, CancellationToken token = default)
    {
        if (runId == source.RunId) throw new BenchmarkException("continuation_requires_new_run");
        return RunCoreAsync(source.Plan, factory, runId, BenchmarkContinuation.UnstartedOrders(source), source.RunId, token);
    }

    public async Task<BenchmarkRun> RunSelectedAsync(BenchmarkInterruptedSelection source, IBenchmarkTrialFactory factory,
        Guid runId, CancellationToken token = default)
    {
        var selected = source.UnstartedOrders();
        var result = await RunCoreAsync(source.SourceApproval.Plan,factory,runId,selected,null,token);
        var settings = new Dictionary<string,string>(result.Settings)
        {
            ["sourceApprovalId"] = source.SourceApproval.Id.ToString(),
            ["continuationPolicy"] = "confirmed_unstarted_after_interrupted_prefix; separate_batch; no_retry",
            ["originalTrialOrders"] = string.Join(",",selected.Order()),
            ["sourceObservations"] = "in_memory_trial_export_unavailable; durable_evidence_retained"
        };
        return result with { Settings = settings };
    }

    private async Task<BenchmarkRun> RunCoreAsync(BenchmarkPlan plan, IBenchmarkTrialFactory factory,
        Guid runId, IReadOnlySet<int>? selected, Guid? sourceRunId, CancellationToken token)
    {
        BenchmarkValidation.Plan(plan);
        if (runId == Guid.Empty) throw new BenchmarkException("invalid_run_id");
        var started = clock.GetUtcNow().UtcDateTime;
        var trials = new List<BenchmarkTrial>();
        var order = 0;
        for (var repetition = 1; repetition <= plan.Repetitions; repetition++)
            foreach (var scenario in plan.Scenarios)
                foreach (var test in plan.Cases)
                    for (var armIndex = 0; armIndex < plan.Arms.Count; armIndex++)
                    {
                        var arm = plan.Arms[(armIndex + (plan.RotateArmOrder ? repetition - 1 : 0)) % plan.Arms.Count];
                        var number = scenario == "cold" ? 1 : scenario == "repeated" ? plan.RepeatedRequests : plan.ConcurrentClients;
                        IBenchmarkTrial? environment = null;
                        var samples = new List<BenchmarkSample>();
                        IReadOnlyList<BenchmarkCall> calls = [];
                        string? failure = null;
                        order++;
                        if (selected is not null && !selected.Contains(order)) continue;
                        try
                        {
                            token.ThrowIfCancellationRequested();
                            environment = await factory.CreateAsync(arm,
                                plan.Snapshots.Single(s => s.Id == test.SnapshotId), order.ToString("D6"), token);
                            if (checkpoint is not null) await checkpoint.InitializedAsync(order, environment.State);
                            async Task<BenchmarkSample> Execute(int occurrence)
                            {
                                var watch = Stopwatch.StartNew();
                                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                                timeout.CancelAfter(TimeSpan.FromSeconds(plan.RequestTimeoutSeconds));
                                try
                                {
                                    var result = await environment.ExecuteAsync(test, timeout.Token);
                                    BenchmarkValidation.Answer(result.Answer);
                                    return new(occurrence, result.Status, (decimal)watch.Elapsed.TotalMilliseconds,
                                        result.FirstUsableMs ?? (result.Answer.Owners.Count > 0 ? (decimal)watch.Elapsed.TotalMilliseconds : null), result.CacheHit, result.Answer,
                                        Quality(test, result.Answer, result.Failure), result.Failure);
                                }
                                catch (Exception e)
                                {
                                    var code = e is OperationCanceledException
                                        ? token.IsCancellationRequested ? "cancelled" : "deadline_exceeded" : SafeFailure(e);
                                    return new(occurrence, "failed", (decimal)watch.Elapsed.TotalMilliseconds,
                                        null, null, BenchmarkAnswer.Empty, Quality(test, BenchmarkAnswer.Empty, code), code);
                                }
                            }
                            if (scenario == "concurrent")
                            {
                                var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                                var tasks = Enumerable.Range(1, number).Select(async i =>
                                { await start.Task; return await Execute(i); }).ToArray();
                                start.SetResult();
                                samples.AddRange(await Task.WhenAll(tasks));
                            }
                            else
                                for (var i = 1; i <= number; i++) samples.Add(await Execute(i));
                        }
                        catch (Exception e)
                        {
                            failure = token.IsCancellationRequested ? "cancelled" : SafeFailure(e);
                            for (var i = 1; i <= number; i++)
                                samples.Add(new(i, "failed", 0, null, null, BenchmarkAnswer.Empty, Quality(test, BenchmarkAnswer.Empty, failure), failure));
                        }
                        finally
                        {
                            if (environment is not null)
                            {
                                try { await environment.DisposeAsync(); }
                                catch (Exception e) { failure = SafeFailure(e); }
                                try
                                {
                                    using var accounting = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                                    calls = await environment.CallsAsync(accounting.Token);
                                }
                                catch (Exception) { failure = "accounting_unavailable"; }
                            }
                        }
                        trials.Add(new(order, arm, scenario, repetition, test.Id, test.Query, test.QueryLanguage,
                            environment?.State, samples.OrderBy(s => s.Occurrence).ToArray(), calls, failure));
                        if (checkpoint is not null) await checkpoint.CompletedAsync(trials[^1]);
                    }
        var settings = new Dictionary<string, string>(factory.Settings);
        if (sourceRunId is { } source)
        {
            settings["continuationOfRunId"] = source.ToString();
            settings["continuationPolicy"] = "only_uninitialized_allocation_stopped_trials; no_retry; separate_batch";
            settings["originalTrialOrders"] = string.Join(",", selected!.Order());
        }
        return new(BenchmarkProtocol.Version, runId, plan.Id, factory.Mode, plan.ReferenceStatus,
            BenchmarkProtocol.Boundary, started, clock.GetUtcNow().UtcDateTime, plan, settings,
            trials, BenchmarkScoring.Aggregate(trials), token.IsCancellationRequested,
            trials.Any(t => t.Failure is not null || t.Samples.Any(s => s.Failure is not null)) ? "incomplete_trial" : null);
    }

    private static BenchmarkQuality? Quality(BenchmarkCase test, BenchmarkAnswer answer, string? failure)
    {
        var quality = BenchmarkScoring.Score(test, answer);
        return failure is not null && quality is not null ? quality with { ExactMatch = false } : quality;
    }

    public static string SafeFailure(Exception e) => e switch
    {
        BenchmarkException b => b.Code,
        OperationCanceledException => "cancelled",
        LexiLoop.Application.Dictionary.Ai.DictionaryAiProviderException p => p.ReasonCode,
        _ => "execution_failed"
    };
}
