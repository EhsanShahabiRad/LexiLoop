using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class DictionaryQueryDispatchGate(TimeProvider? timeProvider = null) : IDisposable, IAsyncDisposable
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim initialization = new(1, 1);
    private NpgsqlConnection? connection;
    private DateTimeOffset? readyAt;
    private bool stopped;
    private int disposed;
    private int observers;

    public bool Ready => !stopped && connection?.State == System.Data.ConnectionState.Open
        && readyAt.HasValue && clock.GetUtcNow() >= readyAt;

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

    public async Task<bool> InitializeAsync(LexiLoopDbContext db, IDictionaryQueryAllocation allocation, CancellationToken token)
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
            var candidate = new NpgsqlConnection(db.Database.GetConnectionString());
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
            if (await db.DictionaryQueryOperations.AnyAsync(item => item.AllocationId == allocation.AllocationId
                && (item.ExecutionState == Domain.Models.Dictionary.DictionaryQueryExecutionState.Running
                    || item.ExecutionState == Domain.Models.Dictionary.DictionaryQueryExecutionState.Queued), token))
            {
                stopped = true;
                allocation.Stop();
                return false;
            }
            readyAt = clock.GetUtcNow().AddSeconds(60);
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
