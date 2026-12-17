using System.Collections.Concurrent;

namespace LexiLoop.Research.Evaluation;

// Deliberately synthetic: outputs are fixed fixtures, never copied from Expected facts.
public sealed class BenchmarkDemoFactory : IBenchmarkTrialFactory
{
    public static BenchmarkAnswer Generated { get; } = new([
        new("gehen", "simple", "verb", [new(null, [new("go", "To move from one place to another.")])],
            [new("gehen", "infinitive"), new("geht", "finite", "indicative", "present", "third", "singular")])]);
    public string Mode => "synthetic";
    public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>
    { ["warning"] = "Synthetic fixtures only. Not a real LLM, PostgreSQL, latency, cost or linguistic evaluation." };
    public Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string trialId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!BenchmarkProtocol.Arms.Contains(arm)) throw new BenchmarkException("invalid_arm");
        return Task.FromResult<IBenchmarkTrial>(new Trial(arm, new(trialId, snapshot.Id, "synthetic-memory", [], snapshot.InitialData)));
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    private sealed class Trial(string arm, BenchmarkState state) : IBenchmarkTrial
    {
        private readonly SemaphoreSlim generation = new(1, 1);
        private readonly ConcurrentQueue<BenchmarkCall> calls = new();
        private BenchmarkAnswer data = state.InitialData;
        public BenchmarkState State => state;
        public async Task<BenchmarkObservation> ExecuteAsync(BenchmarkCase test, CancellationToken token)
        {
            await generation.WaitAsync(token);
            try
            {
                var match = Match(data, test);
                var cached = match.Owners.Count > 0;
                if (arm == "direct_llm" || arm == "hybrid" && !cached)
                {
                    calls.Enqueue(new(Guid.NewGuid(), "count", "synthetic", "settled", 0, 0, 0, 0, 0, 0, 30));
                    calls.Enqueue(new(Guid.NewGuid(), "generation", "synthetic", "settled", 0, 30, 20, 0, 0, 0, 30));
                    match = Match(Generated, test);
                    if (arm == "hybrid") data = new(data.Owners.Concat(match.Owners).Distinct().ToArray());
                }
                return new(match.Owners.Count == 0 ? "not_found" : "resolved", match, arm == "direct_llm" ? false : cached);
            }
            finally { generation.Release(); }
        }
        private static BenchmarkAnswer Match(BenchmarkAnswer answer, BenchmarkCase test) => new(answer.Owners.Where(o =>
            test.QueryLanguage == "de" ? BenchmarkProtocol.Normalize(o.Lemma) == BenchmarkProtocol.Normalize(test.Query)
                || o.Forms.Any(f => BenchmarkProtocol.Normalize(f.Text) == BenchmarkProtocol.Normalize(test.Query))
                : o.Senses.Any(s => s.Translations.Any(t => BenchmarkProtocol.Normalize(t.Text) == BenchmarkProtocol.Normalize(test.Query))))
            .ToArray());
        public Task<IReadOnlyList<BenchmarkCall>> CallsAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<BenchmarkCall>>(calls.ToArray());
        public ValueTask DisposeAsync() { generation.Dispose(); return ValueTask.CompletedTask; }
    }
}
