using LexiLoop.Api.BackgroundServices;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryCoreCoverageWorkerTests
{
    [Fact]
    public async Task Disabled_worker_does_not_create_a_scope_or_touch_runtime_services()
    {
        using var worker = new DictionaryCoreCoverageWorker(new PoisonScopes(), new());
        await worker.StartAsync(default);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Enabled_worker_uses_fresh_scopes_and_cancels_inflight_processing_on_stop(bool block)
    {
        var state = new State(block);
        var services = new ServiceCollection().AddSingleton(state)
            .AddScoped<IDictionaryCoreCoverageProcessor, Processor>();
        await using var root = services.BuildServiceProvider();
        using var worker = new DictionaryCoreCoverageWorker(root.GetRequiredService<IServiceScopeFactory>(), new(true));
        await worker.StartAsync(default);
        await state.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, state.Active);
        Assert.Equal(state.Created, state.Disposed);
        Assert.True(state.Created >= (block ? 2 : 4));
    }

    private sealed class State(bool block)
    {
        internal readonly bool Block = block;
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Created;
        internal int Disposed;
        internal int Active;
        internal int Calls;
    }

    private sealed class Processor : IDictionaryCoreCoverageProcessor, IDisposable
    {
        private readonly State state;
        private int calls;

        public Processor(State state)
        {
            this.state = state;
            Interlocked.Increment(ref state.Created);
            Interlocked.Increment(ref state.Active);
        }

        public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
        {
            Assert.Equal(1, Interlocked.Increment(ref calls));
            var total = Interlocked.Increment(ref state.Calls);
            if (total >= (state.Block ? 2 : 4))
            {
                state.Ready.TrySetResult();
            }

            if (state.Block)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return false;
        }

        public void Dispose()
        {
            Interlocked.Increment(ref state.Disposed);
            Interlocked.Decrement(ref state.Active);
        }
    }

    private sealed class PoisonScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("Disabled worker must not create scopes.");
    }
}
