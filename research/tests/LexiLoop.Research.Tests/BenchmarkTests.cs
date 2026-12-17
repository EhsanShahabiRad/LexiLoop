using System.Text.Json;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkTests
{
    internal static BenchmarkPlan Plan() => new(BenchmarkProtocol.Version, "synthetic-demo", "synthetic",
        [new("fixture", "Synthetic test fixture; not a linguistic source", "BenchmarkDemoFactory.Generated")],
        [new("headword", "gehen", "de", "cold", [new("lemma", "lemma", "gehen|simple", ["gehen"], ["fixture"]),
            new("go", "translation", "gehen|simple", ["go"], ["fixture"])])],
        [new("cold", BenchmarkAnswer.Empty), new("warm", BenchmarkDemoFactory.Generated)], BenchmarkProtocol.Arms,
        ["cold", "repeated", "concurrent"], Repetitions: 2);

    [Fact]
    public async Task ThreeArmsHaveIndependentStateAndRepeatedConcurrentCallsAreCountedOnce()
    {
        await using var factory = new BenchmarkDemoFactory();
        var plan = Plan(); var run = await new BenchmarkRunner().RunAsync(plan, factory, Guid.NewGuid());
        Assert.Null(run.Failure); Assert.Equal(18, run.Trials.Count);
        Assert.Equal(42, run.Trials.Sum(t => t.Samples.Count));
        Assert.Equal(Enumerable.Range(1, 18), run.Trials.Select(t => t.Order));
        Assert.Equal(new[] { "db_only", "direct_llm", "hybrid" }, run.Trials.Take(3).Select(t => t.Arm));
        Assert.Equal(new[] { "direct_llm", "hybrid", "db_only" }, run.Trials.Skip(9).Take(3).Select(t => t.Arm));
        Assert.All(run.Trials.Where(t => t.Arm == "db_only"), t => { Assert.Empty(t.Calls); Assert.All(t.Samples, s => Assert.Empty(s.Answer.Owners)); });
        Assert.All(run.Trials.Where(t => t.Arm == "direct_llm"), t => Assert.Equal(2 * t.Samples.Count, t.Calls.Count));
        Assert.All(run.Trials.Where(t => t.Arm == "hybrid"), t => Assert.Equal(2, t.Calls.Count));
        Assert.All(run.Trials.Where(t => t.Arm == "hybrid" && t.Scenario == "repeated"), t =>
        { Assert.False(t.Samples[0].CacheHit); Assert.All(t.Samples.Skip(1), s => Assert.True(s.CacheHit)); });
        Assert.All(run.Aggregates.Where(a => a.Arm == "db_only"), a => Assert.Equal(0m, a.Coverage));
    }

    [Fact]
    public async Task DemoDoesNotUseReferenceAnswersToGenerateOutput()
    {
        var plan = Plan(); var test = plan.Cases[0] with { Expected = [new("false", "lemma", "gehen|simple", ["impossible"], ["fixture"])] };
        plan = plan with { Cases = [test] };
        await using var factory = new BenchmarkDemoFactory();
        var run = await new BenchmarkRunner().RunAsync(plan, factory, Guid.NewGuid());
        Assert.All(run.Trials.Where(t => t.Arm == "direct_llm"), t => Assert.All(t.Samples, s =>
        { Assert.Equal("gehen", s.Answer.Owners.Single().Lemma); Assert.Equal(0m, s.Quality!.Coverage); }));
    }

    [Fact]
    public void OnePredictionCannotClaimOverlappingReferencesAndDuplicatePredictionsAreErrors()
    {
        var test = Plan().Cases[0] with { Expected = [
            new("a", "translation", "gehen|simple", ["go", "walk"], ["fixture"]),
            new("b", "translation", "gehen|simple", ["go"], ["fixture"])] };
        var score = BenchmarkScoring.Score(test, BenchmarkDemoFactory.Generated)!;
        Assert.Equal(1, score.Correct); Assert.Equal(1, score.Missing); Assert.Equal(.5m, score.Coverage);
        var answer = BenchmarkDemoFactory.Generated;
        score = BenchmarkScoring.Score(test with { Expected = [test.Expected[0]] }, new(answer.Owners.Concat(answer.Owners).ToArray()))!;
        Assert.Equal(1, score.Correct); Assert.Equal(1, score.Incorrect); Assert.Equal(.5m, score.Precision);
    }

    [Fact]
    public void RequiredFactsWinOverOptionalFactsAndUnlabelledCategoriesAreUnscored()
    {
        var test = Plan().Cases[0] with { Expected = [
            new("optional", "translation", "gehen|simple", ["go"], ["fixture"], false),
            new("required", "translation", "gehen|simple", ["go"], ["fixture"])] };
        var score = BenchmarkScoring.Score(test, BenchmarkDemoFactory.Generated)!;
        Assert.Equal(1, score.Covered); Assert.Equal(1m, score.Coverage); Assert.True(score.Unscored > 0);
        Assert.Single(score.Categories); Assert.Equal(1, score.Categories["translation"].Covered);
        Assert.Null(BenchmarkScoring.Score(test with { Expected = [] }, BenchmarkDemoFactory.Generated));
        Assert.True(BenchmarkScoring.Score(test with { Expected = [], ExpectedEmpty = true }, BenchmarkAnswer.Empty)!.ExactMatch);
    }

    [Fact]
    public void UnknownBillingStaysUnknownAndPhysicalCallsAreDeduplicated()
    {
        var id = Guid.NewGuid();
        var sample = new BenchmarkSample(1, "resolved", 10, 5, true, BenchmarkDemoFactory.Generated, null, null);
        var call = new BenchmarkCall(id, "generation", "test", "unknown", 4, null, null, null, .3m, null);
        var trial = new BenchmarkTrial(1, "hybrid", "concurrent", 1, "a", "gehen", "de", null, [sample], [call, call], null);
        var aggregate = Assert.Single(BenchmarkScoring.Aggregate([trial]));
        Assert.Equal(1, aggregate.PhysicalCalls); Assert.Null(aggregate.ActualUsd); Assert.Null(aggregate.InputTokens);
        Assert.Equal(.3m, aggregate.UnknownReservedUsd); Assert.Equal(10, aggregate.P95Ms);
        Assert.Null(BenchmarkScoring.Percentile([], .95m));
        Assert.Equal(95, BenchmarkScoring.Percentile(Enumerable.Range(1, 100).Select(i => (decimal)i), .95m));
    }

    [Fact]
    public async Task ConcurrentBarrierRunsClientsTogetherAndFailureDoesNotLoseCoverageDenominator()
    {
        var factory = new ConcurrentFactory(); var plan = Plan() with { Arms = ["hybrid"], Scenarios = ["concurrent"], Repetitions = 1 };
        var run = await new BenchmarkRunner().RunAsync(plan, factory, Guid.NewGuid());
        Assert.Equal(3, factory.Maximum); Assert.Equal(3, Assert.Single(run.Trials).Samples.Count);
        var failed = await new BenchmarkRunner().RunAsync(plan, new FailingFactory(), Guid.NewGuid());
        Assert.NotNull(failed.Failure); Assert.Equal(0m, failed.Aggregates.Single().Coverage);
        Assert.All(failed.Trials.Single().Samples, s => { Assert.Equal("execution_failed", s.Failure); Assert.False(s.Quality!.ExactMatch); });
    }

    [Fact]
    public async Task CancelledPlanHasUniqueOrdersAndDoesNotStartEnvironments()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var run = await new BenchmarkRunner().RunAsync(Plan(), new FailingFactory(), Guid.NewGuid(), cts.Token);
        Assert.True(run.Cancelled); Assert.Equal(run.Trials.Count, run.Trials.Select(t => t.Order).Distinct().Count());
        Assert.All(run.Trials.SelectMany(t => t.Samples), s => Assert.Equal("cancelled", s.Failure));
    }

    [Theory]
    [InlineData("cases")][InlineData("snapshots")][InlineData("evidence")]
    public void MalformedNullPlanItemsFailBeforeAnyWork(string property)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(Plan(), BenchmarkProtocol.Json))!;
        node[property] = new System.Text.Json.Nodes.JsonArray((System.Text.Json.Nodes.JsonNode?)null);
        Assert.Throws<BenchmarkException>(() => BenchmarkValidation.Plan(node.Deserialize<BenchmarkPlan>(BenchmarkProtocol.Json)!));
    }

    [Fact]
    public async Task ExportRoundTripsUnicodeNullsQuotesAndRefusesOverwrites()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lexiloop-benchmark-export-" + Guid.NewGuid().ToString("N"));
        var plan = Plan() with { Cases = [Plan().Cases[0] with { Query = "=HYPERLINK(\"untrusted\")" }] };
        await using var factory = new BenchmarkDemoFactory();
        var run = await new BenchmarkRunner().RunAsync(plan, factory, Guid.NewGuid());
        await BenchmarkExport.WriteAsync(run, directory);
        var output = Path.Combine(directory, run.RunId.ToString("N"));
        Assert.Equal(5, Directory.GetFiles(output).Length);
        var read = JsonSerializer.Deserialize<BenchmarkRun>(await File.ReadAllTextAsync(Path.Combine(output, "run.json")), BenchmarkProtocol.Json)!;
        Assert.Equal(run.RunId, read.RunId); Assert.Equal(run.Trials.Count, read.Trials.Count);
        var csv = await File.ReadAllTextAsync(Path.Combine(output, "samples.csv"));
        Assert.Contains("'", csv); Assert.Contains("\"\"untrusted\"\"", csv);
        await Assert.ThrowsAsync<BenchmarkException>(() => BenchmarkExport.WriteAsync(run, directory));
    }

    [Fact]
    public async Task CliValidateDemoAndPreparationRequireNoProviderOrDatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lexiloop-benchmark-cli-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var plan = Path.Combine(directory, "plan.json"); await File.WriteAllTextAsync(plan, JsonSerializer.Serialize(Plan(), BenchmarkProtocol.Json));
        Assert.Equal(0, await EvaluationCommand.ExecuteAsync(["benchmark-validate", plan]));
        Assert.Equal(0, await EvaluationCommand.ExecuteAsync(["benchmark-demo", plan, directory]));
        var invalid = Plan() with { Repetitions = 0 }; await File.WriteAllTextAsync(plan, JsonSerializer.Serialize(invalid, BenchmarkProtocol.Json));
        Assert.Equal(4, await EvaluationCommand.ExecuteAsync(["benchmark-validate", plan]));
        Assert.Equal(4, await EvaluationCommand.ExecuteAsync(["benchmark-run", plan, directory]));
    }

    private sealed class FailingFactory : IBenchmarkTrialFactory
    {
        public string Mode => "test"; public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>();
        public Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string id, CancellationToken token) => throw new InvalidOperationException("private failure text");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class ConcurrentFactory : IBenchmarkTrialFactory, IBenchmarkTrial
    {
        private int active; public int Maximum;
        private readonly TaskCompletionSource all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Mode => "test"; public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>();
        public BenchmarkState State => new("test", "cold", "test", [], BenchmarkAnswer.Empty);
        public Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string id, CancellationToken token) => Task.FromResult<IBenchmarkTrial>(this);
        public async Task<BenchmarkObservation> ExecuteAsync(BenchmarkCase test, CancellationToken token)
        {
            var value = Interlocked.Increment(ref active); Maximum = Math.Max(Maximum, value);
            if (value == 3) all.TrySetResult();
            await all.Task.WaitAsync(token); return new("resolved", BenchmarkDemoFactory.Generated);
        }
        public Task<IReadOnlyList<BenchmarkCall>> CallsAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<BenchmarkCall>>([]);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
