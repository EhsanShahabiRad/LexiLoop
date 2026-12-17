using System.Text.Json;

namespace LexiLoop.Research.Evaluation;

// A single ledger spans every arm and repetition. Unknown reservations are never refunded.
public sealed class BenchmarkLedger : IDisposable
{
    private readonly object sync = new();
    private readonly decimal maximum;
    private readonly DateTime expiry;
    private readonly FileStream? journal;
    private decimal accounted;
    private bool stopped;
    public BenchmarkLedger(decimal maximumUsd, DateTime expiresAtUtc, string? journalPath = null)
    {
        if (maximumUsd <= 0 || expiresAtUtc.Kind != DateTimeKind.Utc || expiresAtUtc <= DateTime.UtcNow)
            throw new BenchmarkException("invalid_ledger");
        maximum = maximumUsd; expiry = expiresAtUtc;
        if (journalPath is not null)
            journal = new(journalPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
        Persist("opened");
    }
    public decimal Remaining { get { lock (sync) { EnsureOpen(); return maximum - accounted; } } }
    public void EnsureOpen()
    {
        lock (sync)
            if (stopped || DateTime.UtcNow >= expiry || accounted >= maximum)
                throw new BenchmarkException("benchmark_allocation_stopped");
    }
    public decimal Reserve(BenchmarkModelProfile profile, int input)
    {
        lock (sync)
        {
            EnsureOpen();
            var value = profile.Reservation(input);
            if (value > maximum - accounted) throw new BenchmarkException("benchmark_cost_limit");
            accounted += value; Persist("reserved"); return value;
        }
    }
    public void Settle(decimal reserved, decimal actual)
    {
        lock (sync)
        {
            if (actual < 0 || actual > reserved) { Stop(); throw new BenchmarkException("invalid_usage_cost"); }
            accounted += actual - reserved; Persist("settled");
        }
    }
    public void ImportHybrid(decimal charged, bool unknown)
    {
        lock (sync)
        {
            if (charged < 0 || charged > maximum - accounted) { Stop(); throw new BenchmarkException("hybrid_budget_mismatch"); }
            accounted += charged; stopped |= unknown; Persist("hybrid_settled");
        }
    }
    public void Stop() { lock (sync) { stopped = true; Persist("stopped"); } }
    private void Persist(string state)
    {
        if (journal is null) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { state, maximumUsd = maximum, accountedUsd = accounted,
            stopped, expiresAtUtc = expiry, atUtc = DateTime.UtcNow });
        journal.Write(bytes); journal.WriteByte(10); journal.Flush(true);
    }
    public void Dispose() => journal?.Dispose();
}
