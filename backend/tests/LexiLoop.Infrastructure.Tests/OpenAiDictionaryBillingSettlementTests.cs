using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using LexiLoop.Infrastructure.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryBillingSettlementTests
{
    [Theory]
    [InlineData("refusal", "provider_refusal")]
    [InlineData("incomplete", "incomplete_provider_response")]
    [InlineData("role", "unexpected_provider_output")]
    [InlineData("multiple", "incomplete_provider_response")]
    public async Task TrustworthyUsageSettlesBeforeRejectedDictionaryPayload(string failure, string reason)
    {
        var fixture = Batch();
        var clock = new TestClock();
        var journal = new Journal(clock);
        var envelope = Envelope(Json(fixture.QueryResult), 983, 138);
        if (failure == "refusal") envelope["output"]![0]!["content"]![0]!["type"] = "refusal";
        if (failure == "incomplete") envelope["status"] = "incomplete";
        if (failure == "role") envelope["output"]![0]!["role"] = "user";
        if (failure == "multiple") envelope["output"]!.AsArray().Add(envelope["output"]![0]!.DeepClone());
        using var transport = Transport(envelope);
        var budget = new OpenAiDictionaryRunBudget(1m);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, budget);
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(fixture.QueryRequest!));
        Assert.Equal(reason, error.ReasonCode);
        Assert.Equal(1, journal.Settlements);
        Assert.Equal(0, journal.Unknown);
        Assert.Equal(0.0001673m, journal.ActualUsd);
        Assert.Equal(0.0001673m, budget.Current.SettledUsd);
        Assert.Equal(0, budget.Current.PendingReservations);
        Assert.Equal(0, budget.Current.UnknownReservations);
        Assert.False(budget.Current.IsStopped);
    }

    [Theory]
    [InlineData("model")]
    [InlineData("tier")]
    [InlineData("usage")]
    [InlineData("settlement")]
    public async Task UntrustworthyBillingOrFailedDurableSettlementStillStopsAndRetains(string failure)
    {
        var fixture = Batch();
        var clock = new TestClock();
        var journal = new Journal(clock) { FailSettlement = failure == "settlement" };
        var envelope = Envelope(Json(fixture.QueryResult), 983, 138);
        if (failure == "model") envelope["model"] = "unapproved-model";
        if (failure == "tier") envelope["service_tier"] = "unapproved-tier";
        if (failure == "usage") envelope["usage"]!["total_tokens"] = 1;
        using var transport = Transport(envelope);
        var budget = new OpenAiDictionaryRunBudget(1m);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, budget);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(fixture.QueryRequest!));
        Assert.Equal(0, journal.Settlements);
        Assert.Equal(1, journal.Unknown);
        Assert.Equal(0, budget.Current.SettledUsd);
        Assert.Equal(1, budget.Current.UnknownReservations);
        Assert.True(budget.Current.IsStopped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureDiagnosticsAreSafeAndCannotChangeBilling(bool observerThrows)
    {
        var fixture = Batch();
        var clock = new TestClock();
        var journal = new Journal(clock);
        var envelope = Envelope(Json(fixture.QueryResult), 983, 138);
        envelope["output"]![0]!["content"]![0]!["type"] = "refusal";
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var transport = Transport(envelope);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, budget);
        JsonNode? observed = null;
        var subscriptions = new List<IDisposable>();
        using var all = DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listener =>
        {
            if (listener.Name != "LexiLoop.OpenAiDictionary") return;
            subscriptions.Add(listener.Subscribe(new Observer<KeyValuePair<string, object?>>(item =>
            {
                if (item.Key != "GenerationRejected" || item.Value is null) return;
                var value = JsonSerializer.SerializeToNode(item.Value, item.Value.GetType(),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                if (value["runId"]?.GetValue<Guid>() != budget.RunId) return;
                observed = value;
                if (observerThrows) throw new InvalidOperationException("Synthetic observer failure.");
            })));
        }));
        try
        {
            var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(fixture.QueryRequest!));
            Assert.Equal("provider_refusal", error.ReasonCode);
            Assert.NotNull(observed);
            Assert.Equal("read_payload", observed["phase"]!.GetValue<string>());
            Assert.True(observed["billingSettled"]!.GetValue<bool>());
            Assert.Equal("provider_refusal", observed["reasonCode"]!.GetValue<string>());
            Assert.DoesNotContain("synthetic-billing-settlement-test", observed.ToJsonString());
            Assert.Equal(0.0001673m, budget.Current.SettledUsd);
            Assert.Equal(0, journal.Unknown);
            Assert.False(budget.Current.IsStopped);
        }
        finally { foreach (var subscription in subscriptions) subscription.Dispose(); }
    }

    [Fact]
    public async Task QueryDiscoveryAcceptsEchoedStrictSchemaWithoutIncreasingParserDepth()
    {
        var request = new DictionaryQueryDiscoveryRequest("gehen", "de", "de", "en", "de-verb-v1",
            "page_1", 1, 4, 64, [], []);
        var result = new DictionaryQueryDiscoveryResult(request.SchemaVersion, request.Stage, "completed",
            new("word", "page_1", 1, "exhausted", [new("gehen", "verb", "word", "headword",
                "gehen", "candidate_1", null, new("de-verb-lexical-identity-v1", "simple"))]), [], null);
        var clock = new TestClock();
        var journal = new Journal(clock);
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new Handler(async outgoing =>
        {
            if (outgoing.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal))
                return Reply("""{"object":"response.input_tokens","input_tokens":983}""");
            var envelope = Envelope(Json(result), 983, 138);
            envelope["text"] = JsonNode.Parse(await outgoing.Content!.ReadAsStringAsync())!["text"]!.DeepClone();
            return Reply(envelope.ToJsonString());
        })), () => "synthetic-schema-echo-test");
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, budget);
        var actual = await provider.DiscoverPageAsync(request);
        Assert.Equal("gehen", Assert.Single(actual.Data!.Candidates).Lemma);
        Assert.Equal(1, journal.Settlements);
        Assert.Equal(0, journal.Unknown);
        Assert.Equal(0.0001673m, budget.Current.SettledUsd);
    }

    [Fact]
    public async Task OverDepthEnvelopeStillStopsWithTheReservationRetained()
    {
        var clock = new TestClock();
        var journal = new Journal(clock);
        var envelope = Envelope(Json(Batch().QueryResult), 983, 138);
        JsonNode nested = new JsonObject();
        for (var index = 0; index < 17; index++) nested = new JsonObject { ["nested"] = nested };
        envelope["metadata"] = nested;
        using var transport = Transport(envelope);
        var budget = new OpenAiDictionaryRunBudget(1m);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [journal], true, clock, budget);
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(Batch().QueryRequest!));
        Assert.Equal("invalid_provider_json", error.ReasonCode);
        Assert.Equal(1, journal.Unknown);
        Assert.Equal(0, journal.Settlements);
        Assert.Equal(1, budget.Current.UnknownReservations);
        Assert.True(budget.Current.IsStopped);
    }

    private sealed class Observer<TValue>(Action<TValue> next) : IObserver<TValue>
    {
        public void OnNext(TValue value) => next(value);
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    private static OpenAiDictionaryTransport Transport(JsonObject envelope) => new(
        new HttpClient(new Handler(request => Task.FromResult(
            request.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal)
                ? Reply("""{"object":"response.input_tokens","input_tokens":983}""")
                : Reply(envelope.ToJsonString())))),
        () => "synthetic-billing-settlement-test");

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var call = new CapturedRequest(request.RequestUri!.AbsoluteUri,
                await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
            return await MatchRequestedModelAsync(await reply(request), call, token);
        }
    }

    private sealed class Journal(TestClock clock) : IDictionaryAiWorkAuthorizer, IDictionaryQueryWorkJournal
    {
        private readonly TestAuthorizer authorizer = new(clock);
        public bool RequiresQueryWork => true;
        public bool FailSettlement { get; init; }
        public int Settlements { get; private set; }
        public int Unknown { get; private set; }
        public decimal ActualUsd { get; private set; }
        public bool OwnsQueryWork(DictionaryAiWorkScope scope) => true;
        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken cancellationToken) =>
            authorizer.GetPermitAsync(scope, cancellationToken);
        public Task<Guid> PrepareCountAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit, CancellationToken token) =>
            Task.FromResult(Guid.NewGuid());
        public Task SettleCountAsync(Guid attemptId, int inputTokens, CancellationToken token) => Task.CompletedTask;
        public Task<Guid> PrepareGenerationAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit,
            Guid countAttemptId, int inputTokens, int maximumOutputTokens, CancellationToken token) =>
            Task.FromResult(Guid.NewGuid());
        public Task<IDisposable> DispatchAsync(Guid attemptId, CancellationToken token) =>
            Task.FromResult<IDisposable>(new Dispatch());
        public Task SettleGenerationAsync(Guid attemptId, int inputTokens, int outputTokens,
            int reasoningTokens, decimal actualUsd, CancellationToken token)
        {
            if (FailSettlement) throw new DictionaryAiProviderException("persistence_unavailable");
            ActualUsd = actualUsd;
            Settlements++;
            return Task.CompletedTask;
        }
        public Task UnknownAsync(Guid attemptId, CancellationToken token)
        {
            Unknown++;
            return Task.CompletedTask;
        }
        private sealed class Dispatch : IDisposable { public void Dispose() { } }
    }
}

