using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Research.Evaluation;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkDirectTests
{
    internal static BenchmarkModelProfile Profile => new("synthetic-model", null, 2, 10, 5, 512);
    private static BenchmarkLedger Ledger() => new(5, DateTime.UtcNow.AddHours(1));

    [Fact]
    public async Task CountAndGenerationUseSameContentAndReferenceAnswersNeverReachProvider()
    {
        var bodies = new List<JsonNode>(); var count = 0;
        using var ledger = Ledger();
        using var http = new HttpClient(new Handler(async (request, token) =>
        {
            bodies.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!);
            return Reply(++count == 1 ? "{\"object\":\"response.input_tokens\",\"input_tokens\":100}" : Payload());
        }));
        var client = new BenchmarkDirectClient(http, () => "synthetic-test", Profile, ledger);
        var test = BenchmarkTests.Plan().Cases[0] with { Expected = [new("private", "lemma", "private", ["PRIVATE_REFERENCE_SENTINEL"], ["fixture"])] };
        var answer = await client.ResolveAsync(test, default);
        Assert.Equal("gehen", answer.Owners.Single().Lemma); Assert.Equal(2, client.Calls.Count);
        foreach (var key in new[] { "model", "instructions", "input", "text" }) Assert.True(JsonNode.DeepEquals(bodies[0][key], bodies[1][key]));
        Assert.DoesNotContain("PRIVATE_REFERENCE_SENTINEL", bodies[1].ToJsonString());
        var ownerSchema = bodies[1]["text"]!["format"]!["schema"]!["properties"]!["owners"]!["items"]!["properties"]!;
        Assert.Equal(new[] { "verb" }, ownerSchema["partOfSpeech"]!["enum"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Equal(new[] { "simple", "separable_prefix_stress", "inseparable_stem_stress", "unknown" },
            ownerSchema["variant"]!["enum"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Null(bodies[1]["reasoning"]); Assert.False(bodies[1]["store"]!.GetValue<bool>());
        Assert.Equal(100, client.Calls[0].CountedInputTokens); Assert.Equal(0, client.Calls[0].InputTokens);
        Assert.Equal(.0004m, client.Calls[1].ActualUsd); Assert.Equal(4.9996m, ledger.Remaining);
    }

    [Fact]
    public async Task CommentaryCanPrecedeOneFinalAnswerButMultipleFinalsAreRejectedAfterBilling()
    {
        var payload = JsonNode.Parse(Payload())!;
        payload["output"]!.AsArray().Insert(0, JsonNode.Parse("{\"type\":\"message\",\"phase\":\"commentary\",\"content\":[{\"type\":\"output_text\",\"text\":\"progress\"}]}"));
        using var ledger = Ledger(); using var http = new HttpClient(new Sequence(Payload: payload.ToJsonString()));
        var client = new BenchmarkDirectClient(http, () => "synthetic", Profile, ledger);
        Assert.Single((await client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default)).Owners);
        payload["output"]!.AsArray().Add(payload["output"]![1]!.DeepClone());
        using var ledger2 = Ledger(); using var http2 = new HttpClient(new Sequence(Payload: payload.ToJsonString()));
        var invalid = new BenchmarkDirectClient(http2, () => "synthetic", Profile, ledger2);
        await Assert.ThrowsAsync<BenchmarkException>(() => invalid.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal("settled", invalid.Calls.Last().State); Assert.True(ledger2.Remaining < 5);
    }

    [Theory]
    [InlineData("missing_usage")][InlineData("cached")][InlineData("wrong_model")][InlineData("timeout")]
    public async Task UntrustworthyBillingRetainsReservationAndBlocksFurtherCalls(string failure)
    {
        var node = JsonNode.Parse(Payload())!;
        if (failure == "missing_usage") node.AsObject().Remove("usage");
        if (failure == "cached") node["usage"]!["input_tokens_details"]!["cached_tokens"] = 1;
        if (failure == "wrong_model") node["model"] = "unexpected";
        using var ledger = Ledger(); var calls = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            if (++calls == 1) return Task.FromResult(Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}"));
            if (failure == "timeout") throw new TaskCanceledException();
            return Task.FromResult(Reply(node.ToJsonString()));
        }));
        var client = new BenchmarkDirectClient(http, () => "synthetic", Profile, ledger);
        await Assert.ThrowsAnyAsync<Exception>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        var last = client.Calls.Last(); Assert.Equal("unknown", last.State); Assert.Null(last.ActualUsd); Assert.True(last.ReservedUsd > 0);
        await Assert.ThrowsAsync<BenchmarkException>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("incomplete")][InlineData("refusal")][InlineData("invalid_json")][InlineData("invalid_pos")][InlineData("uncertain")]
    public async Task ContentFailuresKeepKnownUsageAndDoNotAutomaticallyRetry(string failure)
    {
        var node = JsonNode.Parse(Payload())!;
        if (failure == "incomplete") node["status"] = "incomplete";
        if (failure == "refusal") node["output"]![0]!["content"]![0]!["type"] = "refusal";
        if (failure == "invalid_json") node["output"]![0]!["content"]![0]!["text"] = "{invalid}";
        if (failure == "invalid_pos") node["output"]![0]!["content"]![0]!["text"] = JsonSerializer.Serialize(
            new { status = "completed", reasonCode = (string?)null, owners = new[] { BenchmarkDemoFactory.Generated.Owners[0] with { PartOfSpeech = "noun" } } }, BenchmarkProtocol.Json);
        if (failure == "uncertain") node["output"]![0]!["content"]![0]!["text"] = "{\"status\":\"uncertain\",\"reasonCode\":\"insufficient_confidence\",\"owners\":[]}";
        using var ledger = Ledger(); using var http = new HttpClient(new Sequence(Payload: node.ToJsonString()));
        var client = new BenchmarkDirectClient(http, () => "synthetic", Profile, ledger);
        await Assert.ThrowsAnyAsync<Exception>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal(2, client.Calls.Count); Assert.Equal("settled", client.Calls.Last().State);
        Assert.Equal(.0004m, client.Calls.Last().ActualUsd); Assert.True(ledger.Remaining > 0);
    }

    [Fact]
    public async Task OversizeCountNeverDispatchesGenerationAndExhaustedBudgetNeverRetries()
    {
        using var ledger = Ledger(); var calls = 0;
        using var http = new HttpClient(new Handler((_, _) => { calls++; return Task.FromResult(Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":16384}")); }));
        var client = new BenchmarkDirectClient(http, () => "synthetic", Profile, ledger);
        await Assert.ThrowsAsync<BenchmarkException>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal(1, calls); Assert.Equal(5, ledger.Remaining);
        using var tiny = new BenchmarkLedger(.000001m, DateTime.UtcNow.AddHours(1));
        Assert.Throws<BenchmarkException>(() => tiny.Reserve(Profile, 100)); Assert.Equal(.000001m, tiny.Remaining);
    }

    [Fact]
    public void CustomProfilesRequireExplicitPricesAndRoundTripIntoProductionModelConfiguration()
    {
        var values = new Dictionary<string, string?>(); Profile.AddConfiguration(values, "MAPPING");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Equal(Profile, BenchmarkModelProfile.FromConfiguration(configuration, "MAPPING"));
        var models = LexiLoop.Infrastructure.Dictionary.Ai.OpenAiDictionaryModels.FromConfiguration(configuration);
        Assert.Equal(Profile.Model, models.MappingModel);
        values["OPENAI_DICTIONARY_MAPPING_INPUT_USD_PER_MILLION_TOKENS"] = "0";
        Assert.Throws<BenchmarkException>(() => BenchmarkModelProfile.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), "MAPPING"));
    }

    [Fact]
    public void ApprovalPinsPlanProfilesBudgetExpiryAndExplicitActions()
    {
        var approval = new BenchmarkApproval(Guid.NewGuid(), BenchmarkTests.Plan(), Profile, Profile, Profile, 5, DateTime.UtcNow.AddHours(1), true, true);
        Assert.Throws<BenchmarkException>(() => approval.Validate(DateTime.UtcNow));
        approval = approval with { Plan = approval.Plan with { ReferenceStatus = "source_reviewed" } }; approval.Validate(DateTime.UtcNow);
        Assert.Throws<BenchmarkException>(() => (approval with { AllowPaidProvider = false }).Validate(DateTime.UtcNow));
        Assert.Throws<BenchmarkException>(() => (approval with { MaximumUsd = 0 }).Validate(DateTime.UtcNow));
        Assert.Throws<BenchmarkException>(() => (approval with { ExpiresAtUtc = DateTime.UtcNow.AddDays(2) }).Validate(DateTime.UtcNow));
    }

    internal static string Payload(string model = "synthetic-model", object? answer = null) => JsonSerializer.Serialize(new
    {
        model, status = "completed", service_tier = "default",
        usage = new { input_tokens = 100, output_tokens = 20, total_tokens = 120, input_tokens_details = new { cached_tokens = 0 }, output_tokens_details = new { reasoning_tokens = 0 } },
        output = new[] { new { type = "message", phase = "final_answer", content = new[] { new { type = "output_text", text = JsonSerializer.Serialize(
            new { status = "completed", reasonCode = (string?)null, owners = ((BenchmarkAnswer)(answer ?? BenchmarkDemoFactory.Generated)).Owners }, BenchmarkProtocol.Json) } } } }
    });
    internal static HttpResponseMessage Reply(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value, Encoding.UTF8, "application/json") };
    private sealed class Sequence(string Payload) : HttpMessageHandler
    {
        private int calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(Reply(++calls == 1 ? "{\"object\":\"response.input_tokens\",\"input_tokens\":100}" : Payload));
    }
    internal sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
