using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Research.Evaluation;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkOptimizationPostgresTests
{
    [BenchmarkPostgresFact]
    public async Task CachedHybridPersistsExactCostsAndReceiptsBeforeCanonicalReread()
    {
        var plan = BenchmarkTests.Plan() with { Arms = ["hybrid"], Repetitions = 1 };
        var mapping = new BenchmarkModelProfile("gpt-6-luna", "none", .1m, .5m, 20, 4096, SendPromptCacheOptions: true)
            { CachedInputUsdPerMillion = .01m, CacheWrite30mUsdPerMillion = .125m };
        var content = new BenchmarkModelProfile("gpt-6.2-sol", "medium", 2, 10, 75, 4096, SendPromptCacheOptions: true)
            { CachedInputUsdPerMillion = .1m, CacheWrite30mUsdPerMillion = 2.5m };
        var optimization = new BenchmarkOptimizationProfile("E_cache", true, content, true);
        using var fake = new BenchmarkDirectTests.Handler(async (http, token) =>
        {
            var body = JsonNode.Parse(await http.Content!.ReadAsStringAsync(token))!;
            if (body["max_output_tokens"] is null) return BenchmarkDirectTests.Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":2500}");
            Assert.Null(body["instructions"]);
            var input = JsonNode.Parse(body["input"]!.AsArray().Last(n => n!["role"]!.GetValue<string>() == "user")!["content"]!.GetValue<string>())!;
            var schema = input["schemaVersion"]!.GetValue<string>(); object result;
            if (schema == DictionaryLazyContract.ResolutionSchema)
                result = new DictionaryVerbResolutionResult(schema, "query_resolution", "completed",
                    new("word", [new("candidate_1", "gehen", "verb", "word", "simple", "headword", null)]), [], null);
            else if (schema == DictionaryLazyContract.CoreV3Schema)
            {
                var existing = input["existingData"]![0]!["reference"]!.GetValue<string>();
                result = new DictionaryVerbCoreV3Result(schema, "query_resolution", "completed",
                    new("word", [new("owner_1", existing, "gehen", "verb", "word", "simple", "headword", null,
                        [new("sense_generated", null, "sich von einem Ort zu einem anderen bewegen", null, null, null,
                            [new("go", null, null, null)], new("uncertain", "en", null, "missing_context"))])], "exhausted"), [], null,
                    [new("sense_generated", "go", null, new("assessed", "en", "To move from one place to another.", null))]);
            }
            else result = new DictionaryAiCoreQualityResult(schema, input["stage"]!.GetValue<string>(), "completed",
                new(input["candidates"]!.AsArray().Select(c => new DictionaryAiCoreQualityAssessment(c!["reference"]!.GetValue<string>(), "pass", [], null)).ToArray()), [], null);
            var envelope = OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(result, result.GetType(), BenchmarkProtocol.Json),
                input: 2500, model: body["model"]!.GetValue<string>());
            envelope["usage"]!["input_tokens_details"] = new JsonObject
            {
                ["cached_tokens"] = 1000, ["cache_write_tokens"] = 999,
                ["cache_write_tokens_details"] = new JsonObject { ["ttl_30m_tokens"] = 999, ["ttl_12h_tokens"] = 0 }
            };
            return BenchmarkDirectTests.Reply(envelope.ToJsonString());
        });
        var target = new BenchmarkDatabaseTarget(int.Parse(Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_PORT")!),
            Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_DIRECTORY")!);
        await using var factory = BenchmarkLiveFactory.CreateSynthetic(plan, mapping, content, fake,
            Path.Combine(Path.GetTempPath(), "lexiloop-cache-fake-" + Guid.NewGuid().ToString("N")), target, optimization);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var trial = await factory.CreateAsync("hybrid", plan.Snapshots[0], "cache", timeout.Token);
        var response = await trial.ExecuteAsync(plan.Cases[0], timeout.Token);
        Assert.Null(response.Failure);
        Assert.Equal("go", response.Answer.Owners.Single().Senses.Single().Translations.Single().Text);
        await trial.DisposeAsync();
        var calls = await trial.CallsAsync(default);
        var generations = calls.Where(c => c.Kind == "generation").ToArray();
        Assert.Equal(4, generations.Length);
        Assert.All(generations, c => Assert.Equal(new DictionaryAiCacheUsage(1000, 999), c.CacheUsage));
        Assert.Equal(.01128848m, generations.Sum(c => c.ActualUsd));
        Assert.Contains("cached_input_tokens", BenchmarkExport.CallsCsv(new BenchmarkRun(BenchmarkProtocol.Version,
            Guid.NewGuid(), plan.Id, "synthetic_postgres", plan.ReferenceStatus, BenchmarkProtocol.Boundary,
            DateTime.UtcNow, DateTime.UtcNow, plan, factory.Settings, [], [], false, null)));
    }
}
