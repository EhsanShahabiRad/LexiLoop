using System.Net;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryRunBudgetTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveLimitsAreRejected(int maximum) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new OpenAiDictionaryRunBudget(maximum));

    [Fact]
    public void SettlementRefundsOnlyUnusedReservedTokensWithoutDoubleCountingReasoning()
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        var reservation = budget.Reserve(100, 2048);
        Assert.Equal(Cost(100, 2048), budget.Current.AccountedUsd);
        budget.Settle(reservation, 90, 10, 8);
        Assert.Equal(SettledCost(90, 10), budget.Current.AccountedUsd);
        Assert.Equal(budget.Current.AccountedUsd, budget.Current.SettledUsd);
        Assert.Equal(0, budget.Current.PendingReservations);
        budget.Abandon(reservation);
        Assert.False(budget.Current.IsStopped);
        Assert.Throws<DictionaryAiProviderException>(() => budget.Settle(reservation, 90, 10, 8));
        Assert.Equal(SettledCost(90, 10), budget.Current.AccountedUsd);
    }

    [Fact]
    public void ExactCeilingIsAllowedButCannotBeReservedTwice()
    {
        var amount = Cost(100, 2048);
        var budget = new OpenAiDictionaryRunBudget(amount);
        var reservation = budget.Reserve(100, 2048);
        budget.EnsureCanDispatch();
        Assert.Equal("run_cost_limit", Assert.Throws<DictionaryAiProviderException>(
            () => budget.Reserve(1, 1)).ReasonCode);
        Assert.Equal("run_cost_limit", Assert.Throws<DictionaryAiProviderException>(budget.EnsureCanStart).ReasonCode);
        budget.Settle(reservation, 100, 2048, 0);
        Assert.Equal(SettledCost(100, 2048), budget.Current.AccountedUsd);
    }

    [Fact]
    public async Task ConcurrentReservationsCannotSpendTheSameBalance()
    {
        var budget = new OpenAiDictionaryRunBudget(Cost(100, 2048));
        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(() =>
        {
            try { return budget.Reserve(100, 2048); }
            catch (DictionaryAiProviderException exception) when (exception.ReasonCode == "run_cost_limit") { return null; }
        })));
        Assert.Single(results, result => result is not null);
        Assert.Equal(1, budget.Current.PendingReservations);
        Assert.Equal(budget.MaximumUsd, budget.Current.AccountedUsd);
    }

    [Fact]
    public void UnknownOutcomeRetainsTheWholeReservationAndPermanentlyStopsTheRun()
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        var reservation = budget.Reserve(100, 2048);
        budget.Abandon(reservation);
        budget.Abandon(reservation);
        Assert.Equal(Cost(100, 2048), budget.Current.AccountedUsd);
        Assert.Equal(0, budget.Current.SettledUsd);
        Assert.Equal(1, budget.Current.UnknownReservations);
        Assert.Equal(0, budget.Current.PendingReservations);
        Assert.Equal("run_suspended", Assert.Throws<DictionaryAiProviderException>(budget.EnsureCanStart).ReasonCode);
        Assert.Equal("run_suspended", Assert.Throws<DictionaryAiProviderException>(budget.EnsureCanDispatch).ReasonCode);
        Assert.Throws<DictionaryAiProviderException>(() => budget.Reserve(1, 1));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(101, 1, 0)]
    [InlineData(100, -1, 0)]
    [InlineData(100, 11, 0)]
    [InlineData(100, 10, -1)]
    [InlineData(100, 10, 11)]
    public void InvalidUsageCannotRefundOrResumeTheRun(int input, int output, int reasoning)
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        var reservation = budget.Reserve(100, 10);
        Assert.Equal("usage_mismatch", Assert.Throws<DictionaryAiProviderException>(
            () => budget.Settle(reservation, input, output, reasoning)).ReasonCode);
        Assert.Equal(Cost(100, 10), budget.Current.AccountedUsd);
        Assert.True(budget.Current.IsStopped);
        Assert.Equal(1, budget.Current.UnknownReservations);
    }

    [Fact]
    public void ReservationCannotBeSettledOrAbandonedByAnotherBudget()
    {
        var first = new OpenAiDictionaryRunBudget(1m);
        var second = new OpenAiDictionaryRunBudget(1m);
        var reservation = first.Reserve(100, 10);
        Assert.Throws<DictionaryAiProviderException>(() => second.Settle(reservation, 100, 10, 0));
        Assert.Throws<DictionaryAiProviderException>(() => second.Abandon(reservation));
        Assert.Equal(0, second.Current.AccountedUsd);
        Assert.Equal(1, first.Current.PendingReservations);
    }

    [Fact]
    public async Task BudgetIsSharedAcrossNewProviderSessionsAndCapsBeforeGeneration()
    {
        var budget = new OpenAiDictionaryRunBudget(Cost(100, 2048) + SettledCost(100, 10));
        using var first = new Session(budget);
        await first.Provider.ResolveAsync(first.Fixture.QueryRequest!);
        using var second = new Session(budget);
        await second.Provider.ResolveAsync(second.Fixture.QueryRequest!);
        Assert.Equal(2, first.Calls.Count);
        Assert.Equal(2, second.Calls.Count);
        Assert.Equal(2 * SettledCost(100, 10), budget.Current.SettledUsd);

        var small = new OpenAiDictionaryRunBudget(Cost(1, 1));
        using var denied = new Session(small);
        await Rejected("run_cost_limit", denied);
        Assert.True(Assert.Single(denied.Calls).IsCount);
        Assert.Empty(denied.Provider.Usage);
    }

    [Theory]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("malformed")]
    [InlineData("missing_usage")]
    [InlineData("wrong_model")]
    [InlineData("wrong_tier")]
    [InlineData("http_retry")]
    [InlineData("cache_write")]
    [InlineData("invalid_cached")]
    public async Task UnknownBillingStopsNewScopesAndRetries(string failure)
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var first = new Session(budget);
        first.Respond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(first.DefaultReply(call));
            if (failure == "network") throw new HttpRequestException("synthetic failure");
            if (failure == "timeout") throw new TaskCanceledException("synthetic failure");
            if (failure == "malformed") return Task.FromResult(Reply("{"));
            if (failure == "http_retry") return Task.FromResult(Reply("{}", 503, 0));
            var envelope = Envelope(Json(first.Fixture.QueryResult));
            if (failure == "missing_usage") envelope.Remove("usage");
            if (failure == "wrong_model") envelope["model"] = "unexpected-model";
            if (failure == "wrong_tier") envelope["service_tier"] = "priority";
            if (failure == "cache_write") envelope["usage"]!["input_tokens_details"] =
                new JsonObject { ["cache_write_tokens"] = 50 };
            if (failure == "invalid_cached") envelope["usage"]!["input_tokens_details"] =
                new JsonObject { ["cached_tokens"] = 101 };
            return Task.FromResult(Reply(envelope.ToJsonString()));
        };
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => first.Provider.ResolveAsync(first.Fixture.QueryRequest!));
        Assert.Equal(2, first.Calls.Count);
        Assert.Equal(Cost(100, 2048), budget.Current.AccountedUsd);
        Assert.Equal(1, budget.Current.UnknownReservations);
        Assert.True(budget.Current.IsStopped);
        using var next = new Session(budget);
        await Rejected("run_suspended", next);
        Assert.Empty(next.Calls);
    }

    [Fact]
    public async Task IncompletePayloadWithTrustworthyUsageSettlesAndPreservesTheOriginalRejection()
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var session = new Session(budget);
        session.Respond = (call, _) =>
        {
            var envelope = Envelope(Json(session.Fixture.QueryResult));
            envelope["status"] = "incomplete";
            return Task.FromResult(call.IsCount ? session.DefaultReply(call) : Reply(envelope.ToJsonString()));
        };
        await Rejected("incomplete_provider_response", session);
        Assert.Equal(SettledCost(100, 10), budget.Current.SettledUsd);
        Assert.Equal(0, budget.Current.UnknownReservations);
        Assert.False(budget.Current.IsStopped);
        using var next = new Session(budget);
        await next.Provider.ResolveAsync(next.Fixture.QueryRequest!);
        Assert.Equal(2 * SettledCost(100, 10), budget.Current.SettledUsd);
    }

    [Fact]
    public async Task CancellationRetainsTheReservationAndDoesNotDispatchAgain()
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var session = new Session(budget);
        using var cancellation = new CancellationTokenSource();
        session.Respond = async (call, token) =>
        {
            if (call.IsCount) return session.DefaultReply(call);
            cancellation.Cancel();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Reply("{}");
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.Provider.ResolveAsync(session.Fixture.QueryRequest!, cancellation.Token));
        Assert.True(budget.Current.IsStopped);
        Assert.Equal(Cost(100, 2048), budget.Current.AccountedUsd);
        Assert.Equal(2, session.Calls.Count);
    }

    [Fact]
    public async Task KnownBilledButRejectedCandidateSettlesWithoutClaimingLinguisticSuccess()
    {
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var session = new Session(budget);
        session.Respond = (call, _) => Task.FromResult(call.IsCount ? session.DefaultReply(call)
            : Reply(Envelope("{}").ToJsonString()));
        await Assert.ThrowsAsync<DictionaryAiContractException>(
            () => session.Provider.ResolveAsync(session.Fixture.QueryRequest!));
        Assert.Equal(SettledCost(100, 10), budget.Current.SettledUsd);
        Assert.False(budget.Current.IsStopped);
    }

    [Fact]
    public async Task OptionalRegistrationDoesNotEnableTheDefaultProvider()
    {
        var services = new ServiceCollection();
        var budget = new OpenAiDictionaryRunBudget(1m);
        services.AddSingleton(budget);
        services.AddOpenAiDictionaryProvider(new EmptyConfiguration());
        using var root = services.BuildServiceProvider();
        using var first = root.CreateScope();
        using var second = root.CreateScope();
        Assert.Same(first.ServiceProvider.GetRequiredService<OpenAiDictionaryRunBudget>(),
            second.ServiceProvider.GetRequiredService<OpenAiDictionaryRunBudget>());
        var provider = first.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>();
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(
            () => provider.ResolveAsync(Batch().QueryRequest!));
        Assert.Equal("provider_disabled", exception.ReasonCode);
        Assert.Equal(0, budget.Current.AccountedUsd);
    }

    private static decimal Cost(int input, int output) => input * OpenAiDictionaryRunBudget.MaximumInputUsdPerToken
        + output * OpenAiDictionaryPolicy.OutputUsdPerToken;

    private static decimal SettledCost(int input, int output) => input * OpenAiDictionaryPolicy.InputUsdPerToken
        + output * OpenAiDictionaryPolicy.OutputUsdPerToken;

    private static async Task Rejected(string code, Session session)
    {
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(
            () => session.Provider.ResolveAsync(session.Fixture.QueryRequest!));
        Assert.Equal(code, exception.ReasonCode);
    }

    private sealed class Session : IDisposable
    {
        internal DictionaryAiStageBatch Fixture { get; } = Batch();
        internal List<CapturedRequest> Calls { get; } = [];
        internal Func<CapturedRequest, CancellationToken, Task<HttpResponseMessage>>? Respond { get; set; }
        internal OpenAiDictionaryProvider Provider { get; }
        private readonly OpenAiDictionaryTransport transport;

        internal Session(OpenAiDictionaryRunBudget budget)
        {
            var clock = new TestClock();
            transport = new(new HttpClient(new Handler(async (request, token) =>
            {
                var captured = new CapturedRequest(request.RequestUri!.AbsoluteUri,
                    await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
                Calls.Add(captured);
                var reply = Respond is null ? DefaultReply(captured) : await Respond(captured, token);
                return await MatchRequestedModelAsync(reply, captured, token);
            })), () => "synthetic-test-credential");
            Provider = new(transport, new(clock), [new TestAuthorizer(clock)],
                enabled: true, timeProvider: clock, runBudget: budget);
        }

        internal HttpResponseMessage DefaultReply(CapturedRequest call) => call.IsCount
            ? Reply("""{"object":"response.input_tokens","input_tokens":100}""")
            : Reply(Envelope(Json(Fixture.QueryResult)).ToJsonString());

        public void Dispose() => transport.Dispose();
    }

    private sealed class EmptyConfiguration : IConfiguration
    {
        public string? this[string key] { get => null; set => throw new NotSupportedException(); }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotSupportedException();
        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            send(request, token);
    }
}
