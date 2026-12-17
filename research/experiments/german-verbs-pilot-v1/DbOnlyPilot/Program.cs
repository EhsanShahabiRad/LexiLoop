using System.Diagnostics;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using LexiLoop.Research.Evaluation;

// An experiment-local zero-provider adapter. No .env loading or provider registration.
if (args.Length != 4)
{
    Console.Error.WriteLine("Usage: DbOnlyPilot <plan.json> <port> <data-directory> <output-directory>");
    return 2;
}
try
{
    var plan = JsonSerializer.Deserialize<BenchmarkPlan>(await File.ReadAllTextAsync(args[0]), BenchmarkProtocol.Json)
        ?? throw new BenchmarkException("invalid_plan");
    BenchmarkValidation.Plan(plan);
    if (plan.ReferenceStatus != "source_reviewed") throw new BenchmarkException("reviewed_reference_required");
    var subset = plan with { Arms = ["db_only"] };
    var target = new BenchmarkDatabaseTarget(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), args[2]);
    target.Validate();
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
    await using var factory = new DatabaseOnlyFactory(subset, target);
    var run = await new BenchmarkRunner().RunAsync(subset, factory, Guid.NewGuid(), cancellation.Token);
    await BenchmarkExport.WriteAsync(run, args[3]);
    Console.WriteLine(Path.Combine(Path.GetFullPath(args[3]), run.RunId.ToString("N")));
    return run.Failure is null && !run.Cancelled ? 0 : 3;
}
catch (Exception error)
{
    Console.Error.WriteLine(BenchmarkRunner.SafeFailure(error));
    return 2;
}

sealed class DatabaseOnlyFactory(BenchmarkPlan plan, BenchmarkDatabaseTarget target) : IBenchmarkTrialFactory
{
    public string Mode => "measured_db_only";
    public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>
    {
        ["provider"] = "none; no transport, credential or AI service is constructed",
        ["runtime"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        ["target"] = JsonSerializer.Serialize(target, BenchmarkProtocol.Json),
        ["databaseRetention"] = "Only newly created databases; retained without reset or deletion",
        ["originalPlanId"] = plan.Id,
        ["subset"] = "DB-only arm; case/snapshot/scenario/repetition settings unchanged"
    };
    public async Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string trialId, CancellationToken token)
    {
        if (arm != "db_only" || !plan.Snapshots.Any(s => JsonSerializer.Serialize(s, BenchmarkProtocol.Json)
            == JsonSerializer.Serialize(snapshot, BenchmarkProtocol.Json)))
            throw new BenchmarkException("snapshot_not_approved");
        var created = await BenchmarkDatabase.CreateAsync(snapshot, trialId, token, target);
        return new DatabaseOnlyTrial(created.Database, created.State, plan);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

sealed class DatabaseOnlyTrial(BenchmarkDatabaseInstance database, BenchmarkState state, BenchmarkPlan plan) : IBenchmarkTrial
{
    public BenchmarkState State => state;
    public async Task<BenchmarkObservation> ExecuteAsync(BenchmarkCase test, CancellationToken token)
    {
        if (!plan.Cases.Any(c => JsonSerializer.Serialize(c, BenchmarkProtocol.Json)
            == JsonSerializer.Serialize(test, BenchmarkProtocol.Json))) throw new BenchmarkException("case_not_approved");
        var watch = Stopwatch.StartNew();
        await using var db = new LexiLoopDbContext(database.Options);
        IDictionaryResolutionStore store = new EfDictionaryLookupService(db, new FakeCurrentUserService());
        var query = new DictionaryResolutionQuery(test.Query, test.QueryLanguage, "de", "en", "de-verb-v1", DateTime.UtcNow);
        var matches = await store.FindAsync(query, token);
        decimal? first = matches.Count > 0 ? (decimal)watch.Elapsed.TotalMilliseconds : null;
        var answer = await BenchmarkDatabase.ProjectAsync(db, matches, test, token);
        return new(answer.Owners.Count == 0 ? "not_found" : "resolved", answer, matches.Count > 0, first);
    }
    public Task<IReadOnlyList<BenchmarkCall>> CallsAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<BenchmarkCall>>([]);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
