using System.Net;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryIsolatedBillingTests
{
    [Fact]
    public async Task IsolatedGenerationExplicitlyDisablesCacheWritesAndAcceptsKnownZeroDetails()
    {
        var fixture = Batch();
        var clock = new TestClock();
        var calls = new List<JsonObject>();
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new Handler(async request =>
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync())!.AsObject();
            calls.Add(body);
            if (request.RequestUri!.AbsolutePath.EndsWith("/input_tokens"))
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            Assert.Equal("explicit", body["prompt_cache_options"]!["mode"]!.GetValue<string>());
            var response = Envelope(Json(fixture.QueryResult));
            response["usage"]!["input_tokens_details"] = new JsonObject
            {
                ["cached_tokens"] = 0, ["cache_write_tokens"] = 0,
                ["cache_write_tokens_details"] = new JsonObject { ["ttl_30m_tokens"] = 0, ["ttl_12h_tokens"] = 0 }
            };
            return Reply(response.ToJsonString());
        })), () => "synthetic-test-credential");
        var budget = new OpenAiDictionaryRunBudget(1);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [new TestAuthorizer(clock)],
            true, clock, budget);
        await provider.ResolveAsync(fixture.QueryRequest!);
        Assert.Equal(2, calls.Count);
        Assert.Equal(0.000015m, budget.Current.SettledUsd);
        Assert.False(budget.Current.IsStopped);
    }

    [Theory]
    [InlineData("cached_tokens")]
    [InlineData("cache_write_tokens")]
    [InlineData("ttl_12h_tokens")]
    [InlineData("total_tokens")]
    public async Task UnexpectedCachingOrInconsistentTotalsRetainTheWholeReservation(string field)
    {
        var fixture = Batch();
        var clock = new TestClock();
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new Handler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/input_tokens"))
                return Task.FromResult(Reply("""{"object":"response.input_tokens","input_tokens":100}"""));
            var response = Envelope(Json(fixture.QueryResult));
            if (field == "total_tokens") response["usage"]!["total_tokens"] = 111;
            else response["usage"]!["input_tokens_details"] = field == "ttl_12h_tokens"
                ? new JsonObject { ["cache_write_tokens_details"] = new JsonObject { ["ttl_12h_tokens"] = 1 } }
                : new JsonObject { [field] = 1 };
            return Task.FromResult(Reply(response.ToJsonString()));
        })), () => "synthetic-test-credential");
        var budget = new OpenAiDictionaryRunBudget(1);
        var provider = new OpenAiDictionaryProvider(transport, new(clock), [new TestAuthorizer(clock)], true, clock, budget);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => provider.ResolveAsync(fixture.QueryRequest!));
        Assert.True(budget.Current.IsStopped);
        Assert.Equal(1, budget.Current.UnknownReservations);
        Assert.Equal(0, budget.Current.SettledUsd);
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var call = new CapturedRequest(request.RequestUri!.AbsoluteUri,
                await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
            return await MatchRequestedModelAsync(await send(request), call, token);
        }
    }
}

