namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryCallLimiter
{
    private readonly object sync = new();
    private readonly Queue<DateTimeOffset> calls = new();
    private readonly Queue<DateTimeOffset> failures = new();
    private readonly TimeProvider clock;
    private int active;
    private DateTimeOffset? openUntil;
    private bool halfOpen;
    private bool disabled;

    public OpenAiDictionaryCallLimiter(TimeProvider? timeProvider = null)
    {
        clock = timeProvider ?? TimeProvider.System;
    }

    internal IDisposable Enter()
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

            if (active >= 2 || calls.Count >= 20)
            {
                throw OpenAiDictionaryPolicy.Reject("rate_limit");
            }

            if (openUntil is not null)
            {
                halfOpen = true;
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

    private sealed class Slot(OpenAiDictionaryCallLimiter owner) : IDisposable
    {
        private OpenAiDictionaryCallLimiter? current = owner;

        public void Dispose() => Interlocked.Exchange(ref current, null)?.Exit();
    }
}
