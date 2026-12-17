namespace LexiLoop.Research.Evaluation;

// The outer limiter spans Direct and Hybrid. Production's own dispatch limits remain active.
public sealed class BenchmarkRateHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly SemaphoreSlim concurrency = new(2, 2);
    private readonly Queue<DateTime> calls = new();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        await concurrency.WaitAsync(token);
        try
        {
            while (true)
            {
                TimeSpan delay;
                lock (calls)
                {
                    var now = DateTime.UtcNow;
                    while (calls.TryPeek(out var old) && now - old >= TimeSpan.FromMinutes(1)) calls.Dequeue();
                    if (calls.Count < 20) { calls.Enqueue(now); break; }
                    delay = calls.Peek().AddMinutes(1) - now;
                }
                await Task.Delay(delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1), token);
            }
            var response = await base.SendAsync(request, token);
            try
            {
                await response.Content.LoadIntoBufferAsync(1048576, token);
                return response;
            }
            catch { response.Dispose(); throw; }
        }
        finally { concurrency.Release(); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) concurrency.Dispose();
        base.Dispose(disposing);
    }
}
