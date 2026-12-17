using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Research.Evaluation;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkPostgresFactAttribute : FactAttribute
{
    public BenchmarkPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_PORT") is null
            || Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_DIRECTORY") is null)
            Skip = "Requires an explicitly selected isolated comparative test cluster; no default application connection.";
    }
}

[Collection("Comparative PostgreSQL")]
public sealed class BenchmarkPostgresTests
{
    [BenchmarkPostgresFact]
    public async Task CurrentMigrationSnapshotsReproduceCoreAndFormReverseLookupWithoutAnyProviderCalls()
    {
        var plan = BenchmarkTests.Plan(); var requests = 0;
        using var fake = new BenchmarkDirectTests.Handler((_, _) => { requests++; throw new InvalidOperationException("DB-only called provider"); });
        await using var factory = BenchmarkLiveFactory.CreateSynthetic(plan, BenchmarkDirectTests.Profile,
            BenchmarkDirectTests.Profile, fake, Journals(), Target());
        await using var warm = await factory.CreateAsync("db_only", plan.Snapshots[1], "warm", default);
        foreach (var (query, language) in new[] { ("gehen", "de"), ("geht", "de"), ("go", "en") })
        {
            var answer = await warm.ExecuteAsync(plan.Cases[0] with { Query = query, QueryLanguage = language }, default);
            Assert.Equal("gehen", answer.Answer.Owners.Single().Lemma); Assert.True(answer.CacheHit);
            Assert.Equal("To move from one place to another.", answer.Answer.Owners[0].Senses[0].Translations[0].Definition);
        }
        Assert.NotEmpty(warm.State.Migrations); Assert.Empty(await warm.CallsAsync(default)); Assert.Equal(0, requests);
        await warm.DisposeAsync();
        await using var cold = await factory.CreateAsync("db_only", plan.Snapshots[0], "cold", default);
        Assert.NotEqual(warm.State.Storage, cold.State.Storage);
        Assert.Empty((await cold.ExecuteAsync(plan.Cases[0], default)).Answer.Owners);
    }

    [BenchmarkPostgresFact]
    public async Task ActualHybridUsesVerifierPersistsRereadsAndCoalescesConcurrentRequests()
    {
        var plan = BenchmarkTests.Plan(); var generated = 0; var diagnostics = new List<string>();
        var contentProfile = BenchmarkDirectTests.Profile with { Model = "synthetic-content", MaxOutputTokens = 4096 };
        Assert.True(contentProfile.Reservation(2500) > .05m);
        using var fake = new BenchmarkDirectTests.Handler(async (http, token) =>
        {
            var body = JsonNode.Parse(await http.Content!.ReadAsStringAsync(token))!;
            if (body["max_output_tokens"] is null) return BenchmarkDirectTests.Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":2500}");
            Interlocked.Increment(ref generated);
            var input = JsonNode.Parse(body["input"]!.GetValue<string>())!;
            diagnostics.Add(input.ToJsonString());
            var schema = input["schemaVersion"]!.GetValue<string>(); object result;
            if (schema == DictionaryLazyContract.ResolutionSchema)
                result = new DictionaryVerbResolutionResult(schema, "query_resolution", "completed",
                    new("word", [new("candidate_1", "gehen", "verb", "word", "simple", "headword", null)]), [], null);
            else if (schema == DictionaryLazyContract.CoreV3Schema)
            {
                var next = input["pageNumber"]!.GetValue<int>() == 3;
                var translation = next ? "walk" : "go";
                var definition = next ? "To move on foot." : "To move from one place to another.";
                var existing = input["existingData"]![0]!["reference"]!.GetValue<string>();
                result = new DictionaryVerbCoreV3Result(schema, "query_resolution", "completed",
                    new("word", [new("owner_1", existing, "gehen", "verb", "word", "simple", "headword", null,
                        [new("sense_new", null, next ? "sich zu Fuss fortbewegen" : "sich von einem Ort zu einem anderen bewegen", null, null, null,
                            [new(translation, null, null, null)], new("uncertain", "en", null, "missing_context"))])], next ? "exhausted" : "more"), [], null,
                    [new("sense_new", translation, null, new("assessed", "en", definition, null))]);
            }
            else
            {
                // The provider transport may compact context; the fake assesses each unchanged candidate reference.
                result = new DictionaryAiCoreQualityResult(schema, input["stage"]!.GetValue<string>(), "completed",
                    new(input["candidates"]!.AsArray().Select(c => new DictionaryAiCoreQualityAssessment(
                        c!["reference"]!.GetValue<string>(), "pass", [], null)).ToArray()), [], null);
            }
            return BenchmarkDirectTests.Reply(OpenAiDictionaryTestRig.Envelope(
                JsonSerializer.Serialize(result, result.GetType(), BenchmarkProtocol.Json), model: body["model"]!.GetValue<string>()).ToJsonString());
        });
        await using var factory = BenchmarkLiveFactory.CreateSynthetic(plan, BenchmarkDirectTests.Profile, contentProfile, fake, Journals(), Target());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var trial = await factory.CreateAsync("hybrid", plan.Snapshots[0], "hybrid", timeout.Token);
        BenchmarkObservation[] answers;
        try { answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => trial.ExecuteAsync(plan.Cases[0], timeout.Token))); }
        catch (Exception e) { throw new Xunit.Sdk.XunitException(e + " Synthetic requests: " + string.Join("\n", diagnostics)); }
        Assert.All(answers, a =>
        {
            Assert.True(a.Failure is null, a.Failure + " Synthetic requests: " + string.Join("\n", diagnostics));
            Assert.Equal(new[] { "go", "walk" }, a.Answer.Owners.Single().Senses.SelectMany(s => s.Translations).Select(t => t.Text).Order());
        });
        var repeat = await trial.ExecuteAsync(plan.Cases[0], timeout.Token); Assert.True(repeat.CacheHit);
        await trial.DisposeAsync(); var calls = await trial.CallsAsync(default);
        Assert.Equal(6, generated); Assert.Equal(12, calls.Count); Assert.All(calls, c => Assert.NotNull(c.ActualUsd));
        Assert.Equal(6, calls.Count(c => c.Kind == "generation"));
        Assert.Contains(calls, c => c.Model == "synthetic-content" && c.ReservedUsd > .05m && c.ActualUsd is not null);
    }
    private static string Journals() => Path.Combine(Path.GetTempPath(), "lexiloop-benchmark-db-test-" + Guid.NewGuid().ToString("N"));
    private static BenchmarkDatabaseTarget Target() => new(int.Parse(Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_PORT")!,
        System.Globalization.CultureInfo.InvariantCulture), Environment.GetEnvironmentVariable("LEXILOOP_BENCHMARK_TEST_DIRECTORY")!);
}
