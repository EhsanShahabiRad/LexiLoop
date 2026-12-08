using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryRunBudget : IDisposable
{
    public const decimal MaximumInputUsdPerToken = 2.5m * OpenAiDictionaryPolicy.InputUsdPerToken;
    private readonly object sync = new();
    private decimal accountedUsd;
    private decimal settledUsd;
    private int pending;
    private int unknown;
    private bool stopped;
    private readonly FileStream? journal;
    private readonly DateTime? expiresAtUtc;
    private bool disposed;

    public OpenAiDictionaryRunBudget(decimal maximumUsd)
    {
        if (maximumUsd <= 0) throw new ArgumentOutOfRangeException(nameof(maximumUsd));
        MaximumUsd = maximumUsd;
    }

    public OpenAiDictionaryRunBudget(decimal maximumUsd, Guid runId, string journalPath, DateTime expiry)
        : this(maximumUsd)
    {
        if (runId == Guid.Empty || expiry.Kind != DateTimeKind.Utc || expiry <= DateTime.UtcNow)
            throw new ArgumentException("A current one-shot allocation is required.");
        RunId = runId;
        expiresAtUtc = expiry;
        // CreateNew deliberately refuses a second host or any restart, including after a crash.
        journal = new FileStream(journalPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            4096, FileOptions.WriteThrough);
        try { Persist(); }
        catch { journal.Dispose(); throw; }
    }

    public Guid RunId { get; } = Guid.NewGuid();
    public decimal MaximumUsd { get; }

    public Snapshot Current
    {
        get
        {
            lock (sync)
                return new(RunId, MaximumUsd, accountedUsd, settledUsd, pending, unknown, stopped);
        }
    }

    public void EnsureCanStart()
    {
        lock (sync)
        {
            EnsureOpen();
            if (accountedUsd >= MaximumUsd) throw Reject("run_cost_limit");
        }
    }

    public void EnsureCanDispatch()
    {
        lock (sync) EnsureOpen();
    }

    public Reservation Reserve(int inputTokens, int maximumOutputTokens)
    {
        lock (sync)
        {
            EnsureOpen();
            if (inputTokens is <= 0 or > OpenAiDictionaryPolicy.MaxInputTokens
                || maximumOutputTokens is <= 0 or > 16_384)
                throw Reject("invalid_run_reservation");
            var amount = inputTokens * MaximumInputUsdPerToken
                + maximumOutputTokens * OpenAiDictionaryPolicy.OutputUsdPerToken;
            if (amount > MaximumUsd - accountedUsd) throw Reject("run_cost_limit");
            accountedUsd += amount;
            pending++;
            Persist();
            return new(this, inputTokens, maximumOutputTokens, amount);
        }
    }

    public void Settle(Reservation reservation, int inputTokens, int outputTokens, int reasoningTokens)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        lock (sync)
        {
            if (reservation.Owner != this || reservation.State != 0)
                throw Reject("invalid_run_reservation");
            if (inputTokens <= 0 || inputTokens > reservation.InputTokens
                || outputTokens < 0 || outputTokens > reservation.MaximumOutputTokens
                || reasoningTokens < 0 || reasoningTokens > outputTokens)
            {
                RetainUnknown(reservation);
                throw Reject("usage_mismatch");
            }
            var actual = Cost(inputTokens, outputTokens);
            accountedUsd -= reservation.ReservedUsd - actual;
            settledUsd += actual;
            pending--;
            reservation.State = 1;
            Persist();
        }
    }

    public void Abandon(Reservation reservation)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        lock (sync)
        {
            if (reservation.Owner != this) throw Reject("invalid_run_reservation");
            if (reservation.State == 0) RetainUnknown(reservation);
        }
    }

    public void Stop()
    {
        lock (sync)
        {
            if (stopped) return;
            stopped = true;
            Persist();
        }
    }

    private void RetainUnknown(Reservation reservation)
    {
        reservation.State = 2;
        pending--;
        unknown++;
        stopped = true;
        Persist();
    }

    private void EnsureOpen()
    {
        if (!stopped && expiresAtUtc.HasValue && DateTime.UtcNow >= expiresAtUtc.Value) Stop();
        if (stopped) throw Reject("run_suspended");
    }

    private void Persist()
    {
        if (journal is null) return;
        try
        {
            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(Current);
            journal.Write(bytes);
            journal.WriteByte((byte)'\n');
            journal.Flush(true);
        }
        catch
        {
            stopped = true;
            throw Reject("run_suspended");
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            try { Stop(); }
            finally { journal?.Dispose(); }
        }
    }

    private static decimal Cost(int inputTokens, int outputTokens) =>
        inputTokens * OpenAiDictionaryPolicy.InputUsdPerToken
        + outputTokens * OpenAiDictionaryPolicy.OutputUsdPerToken;

    private static DictionaryAiProviderException Reject(string reason) => new(reason);

    public sealed record Snapshot(Guid RunId, decimal MaximumUsd, decimal AccountedUsd,
        decimal SettledUsd, int PendingReservations, int UnknownReservations, bool IsStopped);

    public sealed class Reservation
    {
        internal Reservation(OpenAiDictionaryRunBudget owner, int inputTokens,
            int maximumOutputTokens, decimal reservedUsd)
        {
            Owner = owner;
            InputTokens = inputTokens;
            MaximumOutputTokens = maximumOutputTokens;
            ReservedUsd = reservedUsd;
        }

        internal OpenAiDictionaryRunBudget Owner { get; }
        internal int State { get; set; }
        public int InputTokens { get; }
        public int MaximumOutputTokens { get; }
        public decimal ReservedUsd { get; }
    }
}
