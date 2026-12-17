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
    private int cancelled;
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
                return new(RunId, MaximumUsd, accountedUsd, settledUsd, pending, unknown, stopped, cancelled);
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

    public Reservation Reserve(int inputTokens, int maximumOutputTokens, string model = OpenAiDictionaryPolicy.Model)
        => ReserveProfile(inputTokens, maximumOutputTokens, OpenAiDictionaryPolicy.Profile(model));

    internal Reservation ReserveProfile(int inputTokens, int maximumOutputTokens, OpenAiDictionaryModelProfile profile)
    {
        lock (sync)
        {
            EnsureOpen();
            if (inputTokens is <= 0 or > OpenAiDictionaryPolicy.MaxInputTokens
                || maximumOutputTokens is <= 0 or > 16_384)
                throw Reject("invalid_run_reservation");
            var amount = profile.Reservation(inputTokens, maximumOutputTokens);
            if (amount > MaximumUsd - accountedUsd) throw Reject("run_cost_limit");
            accountedUsd += amount;
            pending++;
            Persist();
            return new(this, inputTokens, maximumOutputTokens, amount, profile);
        }
    }

    public void Settle(Reservation reservation, int inputTokens, int outputTokens, int reasoningTokens)
        => Settle(reservation, inputTokens, outputTokens, reasoningTokens, DictionaryAiCacheUsage.None);

    internal void Settle(Reservation reservation, int inputTokens, int outputTokens, int reasoningTokens, DictionaryAiCacheUsage cache)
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
            var actual = reservation.Profile.Cost(inputTokens, outputTokens, cache);
            accountedUsd -= reservation.ReservedUsd - actual;
            settledUsd += actual;
            pending--;
            reservation.State = 1;
            Persist();
        }
    }

    internal void MarkDispatched(Reservation reservation)
    {
        lock (sync)
        {
            EnsureOpen();
            if (reservation.Owner != this || reservation.State != 0 || reservation.Dispatched)
                throw Reject("invalid_run_reservation");
            reservation.Dispatched = true;
        }
    }

    internal void CancelBeforeDispatch(Reservation reservation)
    {
        lock (sync)
        {
            if (reservation.Owner != this || reservation.State != 0 || reservation.Dispatched)
                throw Reject("invalid_run_reservation");
            accountedUsd -= reservation.ReservedUsd;
            pending--;
            cancelled++;
            reservation.State = 3;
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

    private static DictionaryAiProviderException Reject(string reason) => new(reason);

    public sealed record Snapshot(Guid RunId, decimal MaximumUsd, decimal AccountedUsd,
        decimal SettledUsd, int PendingReservations, int UnknownReservations, bool IsStopped, int CancelledReservations = 0);

    public sealed class Reservation
    {
        internal Reservation(OpenAiDictionaryRunBudget owner, int inputTokens,
            int maximumOutputTokens, decimal reservedUsd, OpenAiDictionaryModelProfile profile)
        {
            Owner = owner;
            InputTokens = inputTokens;
            MaximumOutputTokens = maximumOutputTokens;
            ReservedUsd = reservedUsd;
            Profile = profile;
        }

        internal OpenAiDictionaryRunBudget Owner { get; }
        internal OpenAiDictionaryModelProfile Profile { get; }
        internal int State { get; set; }
        internal bool Dispatched { get; set; }
        public int InputTokens { get; }
        public int MaximumOutputTokens { get; }
        public decimal ReservedUsd { get; }
    }
}
