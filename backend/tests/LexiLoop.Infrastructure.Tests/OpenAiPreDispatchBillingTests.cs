using System.Net;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiPreDispatchBillingTests
{
    [Theory]
    [InlineData("prepare")]
    [InlineData("recorder")]
    [InlineData("permit")]
    [InlineData("configuration")]
    [InlineData("cleanup")]
    public async Task ProvenPreparationFailureCancelsReservationsWithoutUsageOrSuspendingTheRun(string failure)
    {
        var clock = new TestClock();
        var journal = new Journal(clock) { Failure = failure };
        var calls = new List<CapturedRequest>();
        var keyReads = 0;
        Func<string?>? key = failure == "configuration" ? () => ++keyReads == 2 ? null : "synthetic-predispatch-credential" : null;
        using var transport = Transport(calls, key);
        using var run = new OpenAiDictionaryRunBudget(.1m);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, run);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(Batch().QueryRequest!));
        Assert.True(Assert.Single(calls).IsCount);
        Assert.Empty(provider.Usage);
        Assert.Equal(0m, run.Current.AccountedUsd);
        Assert.Equal(0m, run.Current.SettledUsd);
        Assert.Equal(0, run.Current.PendingReservations);
        Assert.Equal(0, run.Current.UnknownReservations);
        Assert.Equal(1, run.Current.CancelledReservations);
        Assert.False(run.Current.IsStopped);
        Assert.Equal(0, journal.Unknown);
        journal.Failure = null;
        await provider.ResolveAsync(Batch().QueryRequest!);
        Assert.True(Assert.Single(provider.Usage).IsSettled);
        Assert.True(run.Current.SettledUsd > 0);
        Assert.False(run.Current.IsStopped);
    }

    [Fact]
    public async Task AmbiguousDurableDispatchStillRetainsItsReservationAndStopsTheRun()
    {
        var clock = new TestClock();
        var journal = new Journal(clock) { Failure = "dispatch" };
        var calls = new List<CapturedRequest>();
        using var transport = Transport(calls);
        using var run = new OpenAiDictionaryRunBudget(.1m);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, run);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(Batch().QueryRequest!));
        Assert.True(Assert.Single(calls).IsCount);
        Assert.False(Assert.Single(provider.Usage).IsSettled);
        Assert.Equal(1, run.Current.UnknownReservations);
        Assert.Equal(0, run.Current.CancelledReservations);
        Assert.Equal(1, journal.Unknown);
        Assert.True(run.Current.IsStopped);
        Assert.True(run.Current.AccountedUsd > 0);
    }

    [Fact]
    public void CancelCannotReleaseDispatchedSettledForeignOrAlreadyCancelledReservations()
    {
        using var run = new OpenAiDictionaryRunBudget(1);
        using var other = new OpenAiDictionaryRunBudget(1);
        var cancelled = run.Reserve(100, 100);
        Assert.Throws<DictionaryAiProviderException>(() => Invoke(other, "CancelBeforeDispatch", cancelled));
        Invoke(run, "CancelBeforeDispatch", cancelled);
        Assert.Throws<DictionaryAiProviderException>(() => Invoke(run, "CancelBeforeDispatch", cancelled));
        var sent = run.Reserve(100, 100);
        Invoke(run, "MarkDispatched", sent);
        Assert.Throws<DictionaryAiProviderException>(() => Invoke(run, "CancelBeforeDispatch", sent));
        run.Settle(sent, 100, 10, 0);
        Assert.Throws<DictionaryAiProviderException>(() => Invoke(run, "CancelBeforeDispatch", sent));
        Assert.Equal(1, run.Current.CancelledReservations);
        Assert.Equal(0, run.Current.UnknownReservations);
    }

    private static void Invoke(OpenAiDictionaryRunBudget budget, string name, OpenAiDictionaryRunBudget.Reservation reservation)
    {
        try { typeof(OpenAiDictionaryRunBudget).GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(budget, [reservation]); }
        catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw(); }
    }

    private static OpenAiDictionaryTransport Transport(List<CapturedRequest> calls, Func<string?>? key = null) => new(
        new HttpClient(new Handler(async (request, token) =>
        {
            var call = new CapturedRequest(request.RequestUri!.AbsoluteUri,
                await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
            calls.Add(call);
            var response = call.IsCount ? Reply("""{"object":"response.input_tokens","input_tokens":100}""")
                : Reply(Envelope(Json(Batch().QueryResult)).ToJsonString());
            return await MatchRequestedModelAsync(response, call, token);
        })), key ?? (() => "synthetic-predispatch-credential"));

    private sealed class Journal(TestClock clock) : IDictionaryAiWorkAuthorizer, IDictionaryQueryWorkJournal, IDictionaryAiWorkAttemptRecorder
    {
        private readonly TestAuthorizer inner = new(clock);
        private bool prepared;
        private bool dispatched;
        public string? Failure { get; set; }
        public int Unknown { get; private set; }
        public bool RequiresQueryWork => true;
        public bool OwnsQueryWork(DictionaryAiWorkScope scope) => true;
        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken token)
        {
            if (prepared && Failure == "permit") throw new DictionaryAiProviderException("work_not_owned");
            return inner.GetPermitAsync(scope, token);
        }
        public Task<Guid> PrepareCountAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken token) =>
            Task.FromResult(Guid.NewGuid());
        public Task SettleCountAsync(Guid id, int input, CancellationToken token) => Task.CompletedTask;
        public Task<Guid> PrepareGenerationAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, Guid count,
            int input, int output, CancellationToken token)
        {
            if (Failure == "prepare") throw new DictionaryAiProviderException("chain_budget_limit");
            prepared = true; dispatched = false; return Task.FromResult(Guid.NewGuid());
        }
        public Task RecordAttemptAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken token)
        {
            if (Failure is "recorder" or "cleanup") throw new DictionaryAiProviderException("work_not_owned");
            return Task.CompletedTask;
        }
        public Task<IDisposable> DispatchAsync(Guid id, CancellationToken token)
        {
            if (prepared)
            {
                dispatched = true;
                if (Failure == "dispatch") throw new DictionaryAiProviderException("persistence_unavailable");
            }
            return Task.FromResult<IDisposable>(new Lease());
        }
        public Task SettleGenerationAsync(Guid id, int input, int output, int reasoning, decimal usd, CancellationToken token) => Task.CompletedTask;
        public Task UnknownAsync(Guid id, CancellationToken token)
        {
            if (Failure == "cleanup") throw new DictionaryAiProviderException("persistence_unavailable");
            if (dispatched) Unknown++; return Task.CompletedTask;
        }
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
