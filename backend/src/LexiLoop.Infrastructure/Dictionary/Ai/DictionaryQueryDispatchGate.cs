using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class DictionaryQueryDispatchGate(TimeProvider? timeProvider = null, DictionaryQueryRuntimePolicy? policy = null) : IDisposable, IAsyncDisposable
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim initialization = new(1, 1);
    private NpgsqlConnection? connection;
    private DateTimeOffset? readyAt;
    private bool stopped;
    private int disposed;
    private int observers;

    public bool Ready => !stopped && connection?.State == System.Data.ConnectionState.Open
        && WarmupComplete;

    private bool WarmupComplete => readyAt.HasValue && clock.GetUtcNow() >= readyAt;

    internal IDisposable? TryObserve()
    {
        if (Interlocked.Increment(ref observers) <= 10) return new Observer(this);
        Interlocked.Decrement(ref observers);
        return null;
    }

    private sealed class Observer(DictionaryQueryDispatchGate gate) : IDisposable
    {
        private DictionaryQueryDispatchGate? owner = gate;
        public void Dispose()
        {
            var current = Interlocked.Exchange(ref owner, null);
            if (current is not null) Interlocked.Decrement(ref current.observers);
        }
    }

    public async Task<bool> InitializeAsync(LexiLoopDbContext db, IDictionaryQueryAllocation allocation,
        OpenAiDictionaryCallLimiter limiter, CancellationToken token)
    {
        await initialization.WaitAsync(token);
        NpgsqlConnection? pending = null;
        try
        {
            if (stopped || !allocation.IsActive) return false;
            if (connection is not null)
            {
                if (connection.State != System.Data.ConnectionState.Open) { stopped = true; allocation.Stop(); }
                return Ready;
            }
            var candidate = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
                { Pooling = false }.ConnectionString);
            pending = candidate;
            await candidate.OpenAsync(token);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(744991002)", candidate);
            if (await command.ExecuteScalarAsync(token) is not true)
            {
                await candidate.DisposeAsync();
                return false;
            }
            connection = candidate;
            pending = null;
            if (allocation.CanResumeAfterRestart)
            {
                await RecoverRuntimeAsync(db, allocation, token);
                if (!allocation.IsActive) { stopped = true; return false; }
            }
            if (await db.DictionaryQueryOperations.AnyAsync(item => item.AllocationId == allocation.AllocationId
                && (item.ExecutionState == Domain.Models.Dictionary.DictionaryQueryExecutionState.Running
                    || item.ExecutionState == Domain.Models.Dictionary.DictionaryQueryExecutionState.Queued), token))
            {
                stopped = true;
                allocation.Stop();
                return false;
            }
            BeginWarmup(limiter, await RecentDispatchesAsync(db, token));
            return Ready;
        }
        catch
        {
            stopped = true;
            allocation.Stop();
            if (pending is not null) await pending.DisposeAsync();
            if (connection is not null) await connection.DisposeAsync();
            connection = null;
            throw;
        }
        finally { initialization.Release(); }
    }

    private async Task<DateTimeOffset[]> RecentDispatchesAsync(LexiLoopDbContext db, CancellationToken token)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var cutoff = now.AddMinutes(-1);
        // Settlement bounds the actual send; an unsettled send may be as recent as takeover.
        var timestamps = await db.DictionaryQueryAttempts.AsNoTracking()
            .Where(a => a.DispatchedAtUtc.HasValue && (a.SettledAtUtc ?? now) > cutoff)
            .Select(a => a.SettledAtUtc ?? now)
            .OrderByDescending(timestamp => timestamp).Take(20).ToArrayAsync(token);
        return timestamps.Select(timestamp => new DateTimeOffset(timestamp)).ToArray();
    }

    private void BeginWarmup(OpenAiDictionaryCallLimiter limiter, IEnumerable<DateTimeOffset> recentDispatches)
    {
        limiter.RestoreRecentCalls(recentDispatches);
        readyAt = clock.GetUtcNow().AddSeconds(10);
    }

    private async Task RecoverRuntimeAsync(LexiLoopDbContext db, IDictionaryQueryAllocation allocation, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(744991001)", token);
        var roots = await db.DictionaryQueryOperations.Where(r => r.AllocationId == allocation.AllocationId).ToArrayAsync(token);
        var ids = roots.Select(r => r.Id).ToArray();
        var attempts = await db.DictionaryQueryAttempts.Where(a => ids.Contains(a.OperationId)
            && (a.State == DictionaryQueryAttemptState.Prepared || a.State == DictionaryQueryAttemptState.Dispatching
                || a.State == DictionaryQueryAttemptState.Unknown)).ToArrayAsync(token);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var attempt in attempts)
        {
            if (attempt.State == DictionaryQueryAttemptState.Prepared) attempt.CancelBeforeDispatch(now);
            else if (attempt.State == DictionaryQueryAttemptState.Dispatching) attempt.MarkUnknown("unknown_billing");
        }
        var uncertain = attempts.Any(a => a.State == DictionaryQueryAttemptState.Unknown);
        var open = roots.Where(r => r.ExecutionState is DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running).ToArray();
        var openIds = open.Select(r => r.Id).ToArray();
        var jobs = await db.DictionaryQueryJobs.Where(j => openIds.Contains(j.OperationId)
            && (j.State == DictionaryQueryJobState.Pending || j.State == DictionaryQueryJobState.InProgress
                || j.State == DictionaryQueryJobState.WaitingExternal)).ToArrayAsync(token);
        foreach (var job in jobs) job.Finish(now, "cancelled", cancelled: true);
        var workIds = jobs.Where(j => j.WorkItemId.HasValue).Select(j => j.WorkItemId!.Value).ToArray();
        await db.DictionaryAiWorkItems.Where(w => workIds.Contains(w.Id)
            && (w.Status == DictionaryAiWorkStatus.Pending || w.Status == DictionaryAiWorkStatus.InProgress))
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Status, DictionaryAiWorkStatus.Failed)
                .SetProperty(w => w.LeaseToken, (Guid?)null).SetProperty(w => w.LeaseExpiresAtUtc, (DateTime?)null)
                .SetProperty(w => w.LastFailureCode, "cancelled").SetProperty(w => w.CompletedAtUtc, now)
                .SetProperty(w => w.UpdatedAtUtc, now), token);
        var isolate = DevelopmentDictionaryAi.AllowsUnsettledHistory(allocation, policy);
        foreach (var root in open) root.Close(now, uncertain ? "unknown_billing" : "cancelled", suspended: uncertain && !isolate);
        if (isolate)
            foreach (var root in roots.Where(r => r.ExecutionState == DictionaryQueryExecutionState.Suspended
                && r.LastFailureCode == "unknown_billing")) root.IsolateUnknownCostFailure(now);
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        if (uncertain && !isolate) allocation.Stop();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stopped = true;
        connection?.Dispose();
        initialization.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stopped = true;
        if (connection is not null) await connection.DisposeAsync();
        initialization.Dispose();
    }
}
