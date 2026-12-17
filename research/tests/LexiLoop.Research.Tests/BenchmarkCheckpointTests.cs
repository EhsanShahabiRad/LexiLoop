using System.Text.Json;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkCheckpointTests
{
    private static string NewDirectory() => Path.Combine(Path.GetTempPath(),"lexiloop-checkpoint-test-"+Guid.NewGuid().ToString("N"));
    private static BenchmarkInterruptedSelection Selection()
    {
        var plan = BenchmarkTests.Plan() with { ReferenceStatus="source_reviewed", Scenarios=["cold"] };
        var p = BenchmarkDirectTests.Profile;
        var approval = new BenchmarkApproval(Guid.NewGuid(),plan,p,p,p,10,DateTime.UtcNow.AddHours(1),true,true);
        return new(BenchmarkInterruptedSelection.CurrentVersion,approval,2,2,true,BenchmarkDirectClient.Instructions,BenchmarkDirectClient.Schema().ToJsonString());
    }
    [Fact]
    public void SelectionNeverIncludesInitializedOrAttemptedPrefix()
    {
        var source = Selection();
        Assert.Equal(new[]{3,4,5,6},source.UnstartedOrders().Order());
        source.ValidateApproval(source.SourceApproval with { Id=Guid.NewGuid() });
        Assert.Throws<BenchmarkException>(()=>source.ValidateApproval(source.SourceApproval));
    }
    [Fact]
    public void AmbiguousInventoryAndPossiblePaidDispatchRefuseSelection()
    {
        var source=Selection();
        Assert.Throws<BenchmarkException>(()=>(source with {NoGenerationDispatched=false}).UnstartedOrders());
        Assert.Throws<BenchmarkException>(()=>(source with {RetainedNewDatabases=3}).UnstartedOrders());
        Assert.Throws<BenchmarkException>(()=>(source with {InitializedPrefix=6,RetainedNewDatabases=6}).UnstartedOrders());
        Assert.Throws<BenchmarkException>(()=>(source with {SourceApproval=source.SourceApproval with {Plan=source.SourceApproval.Plan with {Scenarios=["repeated"]}}}).UnstartedOrders());
    }
    [Fact]
    public void ContinuationCannotIncreaseBudgetOrChangeFrozenConfiguration()
    {
        var source=Selection();var approval=source.SourceApproval with {Id=Guid.NewGuid()};
        Assert.Throws<BenchmarkException>(()=>source.ValidateApproval(approval with {MaximumUsd=11}));
        Assert.Throws<BenchmarkException>(()=>source.ValidateApproval(approval with {Content=approval.Content with {ReasoningEffort="high"}}));
        Assert.Throws<BenchmarkException>(()=>source.ValidateApproval(approval with {Target=new(55480,approval.Target.DataDirectory)}));
        Assert.Throws<BenchmarkException>(()=>(source with {DirectInstructions="changed"}).ValidateApproval(approval));
    }
    [Fact]
    public async Task SelectedRunnerRetainsExactOriginalOrdersAndDurableSamples()
    {
        var source=Selection();var dir=NewDirectory();var runId=Guid.NewGuid();var checkpoint=new BenchmarkCheckpoint(dir);
        await using var factory=new BenchmarkDemoFactory();
        await checkpoint.InitializeAsync(runId,source.SourceApproval.Plan,factory.Settings,source.UnstartedOrders());
        var run=await new BenchmarkRunner(checkpoint:checkpoint).RunSelectedAsync(source,factory,runId);
        Assert.Equal(new[]{3,4,5,6},run.Trials.Select(t=>t.Order));
        Assert.Equal(source.SourceApproval.Id.ToString(),run.Settings["sourceApprovalId"]);
        Assert.Equal(4,Directory.GetFiles(dir,"*.initialized.json").Length);
        Assert.Equal(4,Directory.GetFiles(dir,"*.completed.json").Length);
        foreach(var trial in run.Trials)
        {
            var stored=JsonSerializer.Deserialize<BenchmarkTrial>(await File.ReadAllTextAsync(Path.Combine(dir,trial.Order.ToString("D6")+".completed.json")),BenchmarkProtocol.Json)!;
            Assert.Equal(JsonSerializer.Serialize(trial,BenchmarkProtocol.Json),JsonSerializer.Serialize(stored,BenchmarkProtocol.Json));
        }
        using var header=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir,"header.json")));
        Assert.Equal(runId,header.RootElement.GetProperty("runId").GetGuid());
    }
    [Fact]
    public async Task ExistingCheckpointFilesCannotBeOverwritten()
    {
        var source=Selection();var dir=NewDirectory();var checkpoint=new BenchmarkCheckpoint(dir);
        await checkpoint.InitializeAsync(Guid.NewGuid(),source.SourceApproval.Plan,new Dictionary<string,string>());
        var before=await File.ReadAllTextAsync(Path.Combine(dir,"header.json"));
        await Assert.ThrowsAsync<IOException>(()=>checkpoint.InitializeAsync(Guid.NewGuid(),source.SourceApproval.Plan,new Dictionary<string,string>()));
        Assert.Equal(before,await File.ReadAllTextAsync(Path.Combine(dir,"header.json")));
    }
    [Fact]
    public async Task FileCancellationWorksWithoutConsoleSignalsOrProviderCalls()
    {
        var dir=NewDirectory();var source=Selection();var checkpoint=new BenchmarkCheckpoint(dir);
        await checkpoint.InitializeAsync(Guid.NewGuid(),source.SourceApproval.Plan,new Dictionary<string,string>());
        using var operation=new CancellationTokenSource();using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var watch=checkpoint.WatchCancellationAsync(operation,lifetime.Token);
        await File.WriteAllTextAsync(checkpoint.CancelRequestPath,"requested");await watch;
        Assert.True(operation.IsCancellationRequested);
    }
}
