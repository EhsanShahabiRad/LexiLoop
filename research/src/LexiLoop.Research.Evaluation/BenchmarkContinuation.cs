using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Research.Evaluation;

public static class BenchmarkContinuation
{
    public static IReadOnlySet<int> UnstartedOrders(BenchmarkRun source)
    {
        BenchmarkValidation.Plan(source.Plan);
        if (source.Mode != "live" || source.RunId == Guid.Empty || source.Failure != "incomplete_trial")
            throw new BenchmarkException("invalid_continuation_source");
        var total = source.Plan.Repetitions * source.Plan.Scenarios.Count * source.Plan.Cases.Count * source.Plan.Arms.Count;
        var recorded = RecordedOrders(source, total);
        var selected = new HashSet<int>(); var order = 0; var sourceIndex = 0;
        foreach (var repetition in Enumerable.Range(1, source.Plan.Repetitions))
            foreach (var scenario in source.Plan.Scenarios)
                foreach (var test in source.Plan.Cases)
                    for (var index = 0; index < source.Plan.Arms.Count; index++)
                    {
                        var arm = source.Plan.Arms[(index + (source.Plan.RotateArmOrder ? repetition - 1 : 0)) % source.Plan.Arms.Count];
                        var number = scenario == "cold" ? 1 : scenario == "repeated" ? source.Plan.RepeatedRequests : source.Plan.ConcurrentClients;
                        order++;
                        if (!recorded.Contains(order)) continue; // Missing historical outcomes never become eligible.
                        if (source.Trials.Count <= sourceIndex) throw new BenchmarkException("invalid_continuation_inventory");
                        var trial = source.Trials[sourceIndex++];
                        if (trial.Order != order || trial.Repetition != repetition || trial.Scenario != scenario
                            || trial.Arm != arm || trial.CaseId != test.Id || trial.Query != test.Query
                            || trial.QueryLanguage != test.QueryLanguage || trial.Samples.Count != number)
                            throw new BenchmarkException("invalid_continuation_inventory");
                        if (trial.State is not null) continue; // Includes every dispatched/unknown or initialized failure: never retry.
                        if (trial.Calls.Count != 0 || trial.Failure != "benchmark_allocation_stopped"
                            || !trial.Samples.Select(s => s.Occurrence).Order().SequenceEqual(Enumerable.Range(1, number))
                            || trial.Samples.Any(s => s.Failure != "benchmark_allocation_stopped" || s.Status != "failed"
                                || s.LatencyMs != 0 || s.Answer.Owners.Count != 0))
                            throw new BenchmarkException("ambiguous_unstarted_trial");
                        selected.Add(order);
                    }
        if (source.Trials.Count != sourceIndex || selected.Count == 0) throw new BenchmarkException("invalid_continuation_inventory");
        return selected;
    }

    private static IReadOnlySet<int> RecordedOrders(BenchmarkRun source, int total)
    {
        if (source.Trials.Count == total) return Enumerable.Range(1, total).ToHashSet();
        var policy = source.Settings.GetValueOrDefault("continuationPolicy");
        var lineageKey = policy == "confirmed_unstarted_after_interrupted_prefix; separate_batch; no_retry"
            ? "sourceApprovalId" : policy == "only_uninitialized_allocation_stopped_trials; no_retry; separate_batch"
            ? "continuationOfRunId" : null;
        if (lineageKey is null || !Guid.TryParse(source.Settings.GetValueOrDefault(lineageKey), out var parent)
            || parent == Guid.Empty || parent == source.RunId
            || !source.Settings.TryGetValue("originalTrialOrders", out var text))
            throw new BenchmarkException("invalid_continuation_inventory");
        var parts = text.Split(',');
        var orders = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part, out var value) || value < 1 || value > total)
                throw new BenchmarkException("invalid_continuation_inventory");
            orders.Add(value);
        }
        if (orders.Count != source.Trials.Count || orders.Distinct().Count() != orders.Count
            || text != string.Join(",", orders) || !orders.SequenceEqual(orders.Order())
            || !orders.SequenceEqual(source.Trials.Select(t => t.Order)))
            throw new BenchmarkException("invalid_continuation_inventory");
        return orders.ToHashSet();
    }

    public static void ValidateApproval(BenchmarkRun source, BenchmarkApproval approval)
    {
        _ = UnstartedOrders(source);
        static bool Same<T>(T a, T b) => JsonNode.DeepEquals(JsonSerializer.SerializeToNode(a, BenchmarkProtocol.Json), JsonSerializer.SerializeToNode(b, BenchmarkProtocol.Json));
        if (source.Settings.GetValueOrDefault("approvalId") == approval.Id.ToString()
            || !Same(source.Plan, approval.Plan) || approval.Optimization is not null
            || !Same(JsonSerializer.Deserialize<BenchmarkModelProfile>(source.Settings["mappingProfile"], BenchmarkProtocol.Json)!, approval.Mapping)
            || !Same(JsonSerializer.Deserialize<BenchmarkModelProfile>(source.Settings["contentProfile"], BenchmarkProtocol.Json)!, approval.Content)
            || !Same(JsonSerializer.Deserialize<BenchmarkModelProfile>(source.Settings["directProfile"], BenchmarkProtocol.Json)!, approval.Direct)
            || !Same(JsonSerializer.Deserialize<BenchmarkDatabaseTarget>(source.Settings["target"], BenchmarkProtocol.Json)!, approval.Target)
            || source.Settings["directInstructions"] != BenchmarkDirectClient.Instructions
            || !JsonNode.DeepEquals(JsonNode.Parse(source.Settings["directSchema"]), BenchmarkDirectClient.Schema()))
            throw new BenchmarkException("continuation_configuration_drift");
    }
}
