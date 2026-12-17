using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiResearchOptimizationTests
{
    internal static IConfiguration Configuration(string generationModel = "gpt-6.2-sol", string effort = "medium")
    {
        var values = new Dictionary<string, string?>();
        foreach (var role in new[] { "MAPPING", "CONTENT", "VERIFICATION" })
        {
            var model = role == "MAPPING" ? "gpt-6-luna" : role == "CONTENT" ? generationModel : "gpt-6.2-sol";
            var prefix = "OPENAI_DICTIONARY_" + role;
            var luna = model == "gpt-6-luna";
            values[prefix + "_MODEL"] = model;
            values[prefix + "_REASONING_EFFORT"] = role == "MAPPING" ? "none" : role == "CONTENT" ? effort : "medium";
            values[prefix + "_INPUT_USD_PER_MILLION_TOKENS"] = luna ? "0.1" : "2";
            values[prefix + "_OUTPUT_USD_PER_MILLION_TOKENS"] = luna ? "0.5" : "10";
            values[prefix + "_CACHED_INPUT_USD_PER_MILLION_TOKENS"] = luna ? "0.01" : "0.1";
            values[prefix + "_CACHE_WRITE_30M_USD_PER_MILLION_TOKENS"] = luna ? "0.125" : "2.5";
            values[prefix + "_TIMEOUT_SECONDS"] = role == "MAPPING" ? "20" : "75";
            values[prefix + "_MAX_OUTPUT_TOKENS"] = "4096";
            values[prefix + "_SEND_PROMPT_CACHE_OPTIONS"] = "true";
        }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData("gpt-6.2-sol", "low")]
    [InlineData("gpt-6-luna", "medium")]
    public async Task GenerationOverridesKeepTheIndependentVerifierAndCountedRepresentation(string model, string effort)
    {
        var configuration = Configuration(model, effort);
        var models = OpenAiDictionaryModels.ForResearch(configuration, true, false);
        using var rig = new OpenAiDictionaryTestRig(models: models, enforceCostLimits: false);
        DictionaryReferenceDefinitionTests.Respond(rig, TranslationDefinitionTests.Core());
        await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default);
        for (var index = 0; index < 4; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generated = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            Assert.Equal(index == 0 ? model : "gpt-6.2-sol", generated["model"]!.GetValue<string>());
            Assert.Equal(index == 0 ? effort : "medium", generated["reasoning"]!["effort"]!.GetValue<string>());
            foreach (var field in new[] { "model", "reasoning", "instructions", "input", "text" })
                Assert.True(JsonNode.DeepEquals(count[field], generated[field]), field);
        }
        Assert.Equal(model, rig.Provider.Usage[0].Model);
        Assert.Equal("gpt-6.2-sol", rig.Provider.Usage[1].Model);
        var ordinary = OpenAiDictionaryModels.FromConfiguration(configuration, _ => null);
        Assert.Equal("lexiloop-openai-compact-verb-core-prompt-v2", OpenAiDictionaryPolicy.Prompt(DictionaryLazyContract.CoreV3Schema, ordinary));
    }

    [Fact]
    public async Task StandardOutputRestoresThePreservedBaselineAndDoesNotMutateTheCandidate()
    {
        var baseline = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "Optimization", "baseline-instructions.json")))!;
        using var rig = new OpenAiDictionaryTestRig(models: OpenAiDictionaryModels.ForResearch(Configuration(), true, false), enforceCostLimits: false);
        var candidate = TranslationDefinitionTests.Core();
        DictionaryReferenceDefinitionTests.Respond(rig, candidate);
        var result = await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default);
        Assert.Equal(DictionaryAiCoreQualityContract.Payload(candidate), DictionaryAiCoreQualityContract.Payload(result));
        Assert.Equal(baseline["producer"]!.GetValue<string>(), JsonNode.Parse(rig.Calls[0].Body)!["instructions"]!.GetValue<string>());
        Assert.Equal(baseline["verifier"]!.GetValue<string>(), JsonNode.Parse(rig.Calls[2].Body)!["instructions"]!.GetValue<string>());
        Assert.Equal("lexiloop-openai-compact-verb-core-prompt-v1", rig.Provider.Usage[0].PromptVersion);
        Assert.Equal("lexiloop-openai-compact-translation-quality-prompt-v2", rig.Provider.Usage[1].PromptVersion);
    }

    [Theory]
    [InlineData(40, 0, 0.000224)]
    [InlineData(0, 40, 0.000320)]
    public async Task CacheReadsAndWritesSettleExactlyAndKeepEveryDefinition(int read, int write, double expected)
    {
        using var budget = new OpenAiDictionaryRunBudget(1);
        using var rig = new OpenAiDictionaryTestRig(models: OpenAiDictionaryModels.ForResearch(Configuration(), true, true),
            runBudget: budget, enforceCostLimits: false);
        var candidate = TranslationDefinitionTests.Core();
        DictionaryReferenceDefinitionTests.Respond(rig, candidate);
        AddUsage(rig, read, write);
        var result = await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default);
        Assert.Equal(DictionaryAiCoreQualityContract.Payload(candidate), DictionaryAiCoreQualityContract.Payload(result));
        Assert.All(rig.Provider.Usage, usage =>
        {
            Assert.Equal(Convert.ToDecimal(expected), usage.SettledUsd);
            Assert.Equal(new DictionaryAiCacheUsage(read, write), usage.CacheUsage);
        });
        Assert.Equal(Convert.ToDecimal(expected) * 2, budget.Current.SettledUsd);
        Assert.Equal(0, budget.Current.PendingReservations);
        for (var index = 0; index < 4; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generation = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            Assert.Null(count["instructions"]);
            Assert.Equal("developer", count["input"]![0]!["role"]!.GetValue<string>());
            Assert.Equal("30m", count["input"]![0]!["content"]![0]!["prompt_cache_breakpoint"]!["ttl"]!.GetValue<string>());
            foreach (var field in new[] { "input", "text", "model", "reasoning" })
                Assert.True(JsonNode.DeepEquals(count[field], generation[field]), field);
        }
    }

    [Theory]
    [InlineData(101, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 101)]
    [InlineData(60, 60)]
    public async Task InvalidCachePartitionsNeverBecomeKnownSettlements(int read, int write)
    {
        using var budget = new OpenAiDictionaryRunBudget(1);
        using var rig = new OpenAiDictionaryTestRig(models: OpenAiDictionaryModels.ForResearch(Configuration(), true, true),
            runBudget: budget, enforceCostLimits: false);
        DictionaryReferenceDefinitionTests.Respond(rig, TranslationDefinitionTests.Core());
        AddUsage(rig, read, write);
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(async () => await rig.Provider.ExecuteLazyAsync(
            await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default));
        Assert.Equal("usage_mismatch", error.ReasonCode);
        Assert.Equal(0, budget.Current.SettledUsd);
        Assert.True(budget.Current.IsStopped);
        Assert.Null(Assert.Single(rig.Provider.Usage).SettledUsd);
    }

    [Fact]
    public async Task OrdinaryExecutionStillRejectsNonzeroCacheUsage()
    {
        using var budget = new OpenAiDictionaryRunBudget(1);
        using var rig = new OpenAiDictionaryTestRig(runBudget: budget);
        DictionaryReferenceDefinitionTests.Respond(rig, TranslationDefinitionTests.Core());
        AddUsage(rig, 10, 0);
        Assert.Equal("usage_mismatch", (await Assert.ThrowsAsync<DictionaryAiProviderException>(async () => await rig.Provider.ExecuteLazyAsync(
            await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default))).ReasonCode);
        Assert.True(budget.Current.IsStopped);
    }

    [Fact]
    public async Task FractionalCacheWriteRatesUseTheDurableEightDecimalPrecisionInEveryBudget()
    {
        using var budget = new OpenAiDictionaryRunBudget(1);
        using var rig = new OpenAiDictionaryTestRig(models: OpenAiDictionaryModels.ForResearch(Configuration("gpt-6-luna"), true, true),
            runBudget: budget, enforceCostLimits: false);
        DictionaryReferenceDefinitionTests.Respond(rig, TranslationDefinitionTests.Core());
        AddUsage(rig, 0, 1);
        await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(TranslationDefinitionTests.CoreRequest()), default);
        Assert.Equal(.00001503m, rig.Provider.Usage[0].SettledUsd);
        Assert.Equal(.0003005m, rig.Provider.Usage[1].SettledUsd);
        Assert.Equal(.00031553m, budget.Current.SettledUsd);
        Assert.Equal(budget.Current.AccountedUsd, budget.Current.SettledUsd);
    }

    private static void AddUsage(OpenAiDictionaryTestRig rig, int read, int write)
    {
        var producer = rig.Respond!; var verifier = rig.QualityRespond!;
        rig.Respond = async (call, token) => await Apply(await producer(call, token), call);
        rig.QualityRespond = async (call, token) => await Apply(await verifier(call, token), call);
        async Task<System.Net.Http.HttpResponseMessage> Apply(System.Net.Http.HttpResponseMessage reply,
            OpenAiDictionaryTestRig.CapturedRequest call)
        {
            if (call.IsCount) return reply;
            var body = JsonNode.Parse(await reply.Content.ReadAsStringAsync())!;
            body["usage"]!["input_tokens_details"] = new JsonObject
            {
                ["cached_tokens"] = read, ["cache_write_tokens"] = write,
                ["cache_write_tokens_details"] = new JsonObject { ["ttl_30m_tokens"] = write, ["ttl_12h_tokens"] = 0 }
            };
            reply.Content.Dispose();
            reply.Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            return reply;
        }
    }
}
