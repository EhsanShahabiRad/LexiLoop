using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryRunBudget
{
    public const decimal MaximumInputUsdPerToken = 2.5m * OpenAiDictionaryPolicy.InputUsdPerToken;
    private readonly object sync = new();
    private decimal accountedUsd;
    private decimal settledUsd;
    private int pending;
    private int unknown;
    private bool stopped;

    public OpenAiDictionaryRunBudget(decimal maximumUsd)
    {
        if (maximumUsd <= 0) throw new ArgumentOutOfRangeException(nameof(maximumUsd));
        MaximumUsd = maximumUsd;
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
        lock (sync) stopped = true;
    }

    private void RetainUnknown(Reservation reservation)
    {
        reservation.State = 2;
        pending--;
        unknown++;
        stopped = true;
    }

    private void EnsureOpen()
    {
        if (stopped) throw Reject("run_suspended");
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
