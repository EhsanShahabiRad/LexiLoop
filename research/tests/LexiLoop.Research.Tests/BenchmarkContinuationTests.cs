using System.Text.Json;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkContinuationTests
{
    private static async Task<BenchmarkRun> Source()
    {
        await using var factory = new BenchmarkDemoFactory();
        var run = await new BenchmarkRunner().RunAsync(BenchmarkTests.Plan(), factory, Guid.NewGuid());
        return run with { Mode = "live", Failure = "incomplete_trial", Trials = run.Trials.Select(t =>
            t.Order is 3 or 6 or 9 ? t with { State = null, Calls = [], Failure = "benchmark_allocation_stopped",
                Samples = t.Samples.Select(s => s with { Status = "failed", LatencyMs = 0, Answer = BenchmarkAnswer.Empty,
                    Failure = "benchmark_allocation_stopped" }).ToArray() }
            : t.Order == 2 ? t with { Calls = [new(Guid.NewGuid(), "generation", "test", "unknown", 1, null, null, null, .04m, null)] } : t).ToArray() };
    }

    [Fact]
    public async Task OnlyUnstartedTrialsExecuteWithOriginalCoordinatesAndSeparateLineage()
    {
        var source = await Source();
        await using var factory = new BenchmarkDemoFactory();
        var run = await new BenchmarkRunner().RunUnstartedAsync(source, factory, Guid.NewGuid());
        Assert.Null(run.Failure);
        Assert.Equal(new[] { 3, 6, 9 }, run.Trials.Select(t => t.Order));
        Assert.Equal(7, run.Trials.Sum(t => t.Samples.Count));
        Assert.Equal(source.RunId.ToString(), run.Settings["continuationOfRunId"]);
        Assert.NotEqual(source.RunId, run.RunId);
        Assert.All(run.Trials, t => Assert.NotNull(t.State));
        Assert.DoesNotContain(run.Trials.SelectMany(t => t.Calls), c => c.Id == source.Trials[1].Calls[0].Id);
        Assert.Equal("unknown", source.Trials[1].Calls[0].State);
        Assert.Null(source.Trials[1].Calls[0].ActualUsd);
        Assert.Equal(18, source.Trials.Count);
    }

    [Theory]
    [InlineData("call")]
    [InlineData("wrong_failure")]
    [InlineData("wrong_order")]
    [InlineData("missing_trial")]
    public async Task AmbiguousOrChangedInventoryIsRejectedBeforeFactoryUse(string damage)
    {
        var source = await Source(); var trials = source.Trials.ToArray();
        if (damage == "call") trials[2] = trials[2] with { Calls = source.Trials[1].Calls };
        if (damage == "wrong_failure") trials[2] = trials[2] with { Failure = "deadline_exceeded" };
        if (damage == "wrong_order") trials[2] = trials[2] with { Query = "changed" };
        source = source with { Trials = damage == "missing_trial" ? trials.Skip(1).ToArray() : trials };
        Assert.Throws<BenchmarkException>(() => BenchmarkContinuation.UnstartedOrders(source));
    }

    [Fact]
    public async Task FreshApprovalMustKeepModelsPlanTargetAndDirectBaseline()
    {
        var source = await Source(); var profile = BenchmarkDirectTests.Profile; var oldId = Guid.NewGuid();
        var settings = new Dictionary<string, string>
        {
            ["approvalId"] = oldId.ToString(), ["mappingProfile"] = JsonSerializer.Serialize(profile, BenchmarkProtocol.Json),
            ["contentProfile"] = JsonSerializer.Serialize(profile, BenchmarkProtocol.Json),
            ["directProfile"] = JsonSerializer.Serialize(profile, BenchmarkProtocol.Json),
            ["target"] = JsonSerializer.Serialize(BenchmarkDatabaseTarget.Legacy, BenchmarkProtocol.Json),
            ["directInstructions"] = BenchmarkDirectClient.Instructions, ["directSchema"] = BenchmarkDirectClient.Schema().ToJsonString()
        };
        source = source with { Settings = settings };
        var approval = new BenchmarkApproval(Guid.NewGuid(), source.Plan, profile, profile, profile, 1, DateTime.UtcNow.AddHours(1), true, true);
        BenchmarkContinuation.ValidateApproval(source, approval);
        Assert.Throws<BenchmarkException>(() => BenchmarkContinuation.ValidateApproval(source, approval with { Id = oldId }));
        Assert.Throws<BenchmarkException>(() => BenchmarkContinuation.ValidateApproval(source, approval with { Direct = profile with { MaxOutputTokens = 100 } }));
        Assert.Throws<BenchmarkException>(() => BenchmarkContinuation.ValidateApproval(source, approval with { Plan = source.Plan with { Repetitions = 1 } }));
        await using var factory = new BenchmarkDemoFactory();
        await Assert.ThrowsAsync<BenchmarkException>(() => new BenchmarkRunner().RunUnstartedAsync(source, factory, source.RunId));
    }
}
