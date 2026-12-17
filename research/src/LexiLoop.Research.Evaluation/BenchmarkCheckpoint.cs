using System.Text.Json;

namespace LexiLoop.Research.Evaluation;

// Research-only durable evidence; writes occur outside the measured request stopwatch.
public sealed class BenchmarkCheckpoint(string directory)
{
    public const string Version = "lexiloop-benchmark-checkpoint-v1";
    private readonly string root = Path.GetFullPath(directory);
    public string CancelRequestPath => Path.Combine(root, "cancel.request");
    public async Task InitializeAsync(Guid runId, BenchmarkPlan plan, IReadOnlyDictionary<string,string> settings,
        IReadOnlySet<int>? selected = null)
    {
        if (runId == Guid.Empty) throw new BenchmarkException("invalid_run_id");
        Directory.CreateDirectory(root);
        await WriteAsync("header.json", new { version = Version, runId, startedAtUtc = DateTime.UtcNow,
            plan, settings, selectedOrders = selected?.Order().ToArray() });
    }
    public Task InitializedAsync(int order, BenchmarkState state) =>
        WriteAsync(order.ToString("D6") + ".initialized.json", new { version = Version, order, state });
    public Task CompletedAsync(BenchmarkTrial trial) => WriteAsync(trial.Order.ToString("D6") + ".completed.json", trial);
    private async Task WriteAsync<T>(string name, T value)
    {
        await using var file = new FileStream(Path.Combine(root,name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(file,value,BenchmarkProtocol.Json);
        await file.FlushAsync(); file.Flush(true);
    }
    public async Task WatchCancellationAsync(CancellationTokenSource operation, CancellationToken lifetime)
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                if (File.Exists(CancelRequestPath)) { await operation.CancelAsync(); return; }
                await Task.Delay(100,lifetime);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
}
