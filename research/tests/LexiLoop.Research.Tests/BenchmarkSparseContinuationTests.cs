using System.Text.Json;
using LexiLoop.Research.Evaluation;
namespace LexiLoop.Research.Tests;

public sealed class BenchmarkSparseContinuationTests
{
    private static async Task<BenchmarkRun> Source()
    {
        await using var factory = new BenchmarkDemoFactory();
        var run = await new BenchmarkRunner().RunAsync(BenchmarkTests.Plan(), factory, Guid.NewGuid());
        var trials = run.Trials.Where(t => t.Order >= 2).Select(t => t.Order is 3 or 6 or 9
            ? t with { State = null, Calls = [], Failure = "benchmark_allocation_stopped",
                Samples = t.Samples.Select(s => s with { Status = "failed", LatencyMs = 0,
                    Answer = BenchmarkAnswer.Empty, Failure = "benchmark_allocation_stopped" }).ToArray() }
            : t.Order == 2 ? t with { Calls = [new(Guid.NewGuid(), "generation", "test", "unknown", 1,
                null, null, null, .043525m, null)] } : t).ToArray();
        return run with { Mode = "live", Failure = "incomplete_trial", Trials = trials,
            Settings = new Dictionary<string, string>
            {
                ["continuationPolicy"] = "confirmed_unstarted_after_interrupted_prefix; separate_batch; no_retry",
                ["sourceApprovalId"] = Guid.NewGuid().ToString(),
                ["originalTrialOrders"] = string.Join(",", trials.Select(t => t.Order))
            }};
    }
    [Fact]
    public async Task PartialInventoryNeverInfersEligibilityForMissingOrUnknownSlots()
    {
        var source = await Source();
        Assert.Equal(new[] {3,6,9}, BenchmarkContinuation.UnstartedOrders(source).Order());
        Assert.DoesNotContain(1, BenchmarkContinuation.UnstartedOrders(source));
        Assert.DoesNotContain(2, BenchmarkContinuation.UnstartedOrders(source));
        Assert.Null(source.Trials[0].Calls[0].ActualUsd);
        Assert.Equal(.043525m, source.Trials[0].Calls[0].ReservedUsd);
    }
    [Fact]
    public async Task SparseSelectedSourcePreservesOriginalRelativeOrderAndLineage()
    {
        var source = await Source();
        var trials = source.Trials.Where(t => t.Order is 3 or 6 or 9).ToArray();
        source = source with { Trials = trials, Settings = new Dictionary<string,string>
        {
            ["continuationPolicy"] = "only_uninitialized_allocation_stopped_trials; no_retry; separate_batch",
            ["continuationOfRunId"] = Guid.NewGuid().ToString(), ["originalTrialOrders"] = "3,6,9"
        }};
        var directory = Path.Combine(Path.GetTempPath(),"lexiloop-sparse-checkpoint-"+Guid.NewGuid().ToString("N"));
        var checkpoint = new BenchmarkCheckpoint(directory);
        await using var factory = new BenchmarkDemoFactory();
        var id = Guid.NewGuid();
        await checkpoint.InitializeAsync(id,source.Plan,factory.Settings,BenchmarkContinuation.UnstartedOrders(source));
        var result = await new BenchmarkRunner(checkpoint:checkpoint).RunUnstartedAsync(source,factory,id);
        Assert.Equal(new[] {3,6,9},result.Trials.Select(t=>t.Order));
        Assert.Equal(source.RunId.ToString(),result.Settings["continuationOfRunId"]);
        Assert.Equal("3,6,9",result.Settings["originalTrialOrders"]);
        Assert.Equal(3,Directory.GetFiles(directory,"*.completed.json").Length);
    }
    [Theory]
    [InlineData("missing_lineage")]
    [InlineData("missing_order")]
    [InlineData("duplicate_order")]
    [InlineData("reordered")]
    [InlineData("false_policy")]
    [InlineData("called")]
    public async Task IncompleteOrConflictingSparseEvidenceFailsClosed(string damage)
    {
        var source = await Source();
        var settings = source.Settings.ToDictionary();
        if (damage=="missing_lineage") settings.Remove("sourceApprovalId");
        if (damage=="missing_order") settings["originalTrialOrders"]="3,6,9";
        if (damage=="duplicate_order") settings["originalTrialOrders"]+=",9";
        if (damage=="reordered") settings["originalTrialOrders"]=string.Join(",",source.Trials.Reverse().Select(t=>t.Order));
        if (damage=="false_policy") settings["continuationPolicy"]="allow_missing";
        source=source with {Settings=settings};
        if (damage=="called") source=source with {Trials=source.Trials.Select(t=>t.Order==3?t with {Calls=source.Trials[0].Calls}:t).ToArray()};
        Assert.Throws<BenchmarkException>(()=>BenchmarkContinuation.UnstartedOrders(source));
    }
}
