namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryCallLimiter
{
    private readonly object sync = new();
    private readonly Queue<DateTimeOffset> calls = new();
    private readonly Queue<DateTimeOffset> failures = new();
    private readonly TimeProvider clock;
    private int active;
    private int reserved;
    private DateTimeOffset? openUntil;
    private bool halfOpen;
    private bool disabled;

    public OpenAiDictionaryCallLimiter(TimeProvider? timeProvider = null)
    {
        clock = timeProvider ?? TimeProvider.System;
    }

    internal void RestoreRecentCalls(IEnumerable<DateTimeOffset> timestamps)
    {
        lock (sync)
        {
            var now = clock.GetUtcNow();
            var restored = timestamps.Select(timestamp => timestamp > now ? now : timestamp)
                .Where(timestamp => now - timestamp < TimeSpan.FromMinutes(1));
            // Merge conservatively rather than clearing calls or active reservations.
            var merged = calls.Concat(restored).OrderBy(timestamp => timestamp).ToArray();
            calls.Clear();
            foreach (var timestamp in merged) calls.Enqueue(timestamp);
            Trim(calls, now);
        }
    }

    internal void EnsureNotSuspended()
    {
        lock (sync)
            if (disabled) throw OpenAiDictionaryPolicy.Reject("provider_suspended");
    }

    internal Escrow? ReserveJob()
    {
        lock (sync)
        {
            var now = clock.GetUtcNow();
            Trim(calls, now);
            if (disabled || openUntil is not null && (now < openUntil || halfOpen)
                || calls.Count + reserved + 3 > 20) return null;
            reserved += 3;
            return new Escrow(this);
        }
    }

    internal IDisposable Enter() => Enter(null);

    private IDisposable Enter(Escrow? escrow)
    {
        lock (sync)
        {
            var now = clock.GetUtcNow();
            Trim(calls, now);
            Trim(failures, now);
            if (disabled)
            {
                throw OpenAiDictionaryPolicy.Reject("provider_suspended");
            }

            if (openUntil is not null && (now < openUntil || halfOpen))
            {
                throw OpenAiDictionaryPolicy.Reject("circuit_open");
            }

            if (active >= 2 || calls.Count + (escrow is null ? reserved : 0) >= 20)
            {
                throw OpenAiDictionaryPolicy.Reject("rate_limit");
            }

            if (openUntil is not null)
            {
                halfOpen = true;
            }

            if (escrow is not null)
            {
                if (escrow.Remaining <= 0 || escrow.Disposed) throw OpenAiDictionaryPolicy.Reject("rate_limit");
                escrow.Remaining--;
                reserved--;
            }
            active++;
            calls.Enqueue(now);
            return new Slot(this);
        }
    }

    internal void Success()
    {
        lock (sync)
        {
            if (halfOpen)
            {
                openUntil = null;
                halfOpen = false;
                failures.Clear();
            }
        }
    }

    internal void TransientFailure()
    {
        lock (sync)
        {
            var now = clock.GetUtcNow();
            Trim(failures, now);
            failures.Enqueue(now);
            if (halfOpen || failures.Count >= 5)
            {
                openUntil = now.AddSeconds(60);
                halfOpen = false;
            }
        }
    }

    internal void Disable()
    {
        lock (sync)
        {
            disabled = true;
        }
    }

    private void Exit()
    {
        lock (sync)
        {
            active--;
            if (halfOpen)
            {
                halfOpen = false;
                openUntil = clock.GetUtcNow().AddSeconds(60);
            }
        }
    }

    private static void Trim(Queue<DateTimeOffset> entries, DateTimeOffset now)
    {
        while (entries.TryPeek(out var timestamp) && now - timestamp >= TimeSpan.FromMinutes(1))
        {
            entries.Dequeue();
        }
    }

    internal sealed class Escrow(OpenAiDictionaryCallLimiter owner) : IDisposable
    {
        internal int Remaining = 3;
        internal bool Disposed;
        internal bool ResizeBeforeDispatch(int permissions)
        {
            lock (owner.sync)
            {
                if (Disposed || permissions is < 3 or > 4) throw OpenAiDictionaryPolicy.Reject("rate_limit");
                Trim(owner.calls, owner.clock.GetUtcNow());
                if (owner.calls.Count + owner.reserved + permissions - Remaining > 20) return false;
                owner.reserved += permissions - Remaining;
                Remaining = permissions;
                return true;
            }
        }
        internal IDisposable Enter() => owner.Enter(this);
        public void Dispose()
        {
            lock (owner.sync)
            {
                if (Disposed) return;
                owner.reserved -= Remaining;
                Remaining = 0;
                Disposed = true;
            }
        }
    }

    private sealed class Slot(OpenAiDictionaryCallLimiter owner) : IDisposable
    {
        private OpenAiDictionaryCallLimiter? current = owner;

        public void Dispose() => Interlocked.Exchange(ref current, null)?.Exit();
    }
}
