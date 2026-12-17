using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class TranslationOnlyTests
{
    private static BenchmarkModelProfile Profile => new("synthetic-model", "medium", 2, 10, 5, 512)
        { CachedInputUsdPerMillion = .1m };
    private static TranslationOnlyIdentity Identity(int order = 1) => new(order, $"T04A-{order:000}", "V20", "warf", "form", 1, "werfen");
    private static TranslationOnlyStore Store() => new(Path.Combine(Path.GetTempPath(), "lexiloop-test04a-unit-" + Guid.NewGuid().ToString("N")));

    [Theory]
    [InlineData("[\"throw\",\"cast\"]", true, null)]
    [InlineData("{\"translations\":[\"throw\"]}", false, "translation_array_required")]
    [InlineData("[42,\"throw\"]", false, "translation_string_required")]
    [InlineData("[\" \" ]", false, "empty_translation")]
    [InlineData("[\"throw\",\"throw\"]", false, "exact_duplicate_translation")]
    [InlineData("[]", false, "empty_translation_list")]
    [InlineData("```json\n[\"throw\"]\n```", false, "malformed_translation_json")]
    public void StructuralChecksKeepOriginalCandidates(string payload, bool valid, string? failure)
    {
        var parsed = TranslationList.Parse("T04A-001", payload);
        Assert.Equal(valid, parsed.StructuralValid); Assert.Equal(failure, parsed.Failure);
        Assert.Equal(payload, parsed.OriginalPayload);
        Assert.Equal(parsed.Candidates.Count, parsed.Candidates.Select(c => c.Id).Distinct().Count());
        if (payload == "[42,\"throw\"]") { Assert.Equal("42", parsed.Candidates[0].OriginalJson); Assert.Equal("throw", parsed.Candidates[1].OriginalText); }
        if (failure == "exact_duplicate_translation") { Assert.Equal(2, parsed.Candidates.Count); Assert.Equal(new[] { 2 }, parsed.ExactDuplicateIndices); }
    }
    [Fact]
    public void NormalizationIsRecordedWithoutDroppingOrSemanticallyFilteringCandidates()
    {
        var payload = "[\"  throw  \",\"THROW\",\"unusual unsupported candidate\",\"throw\"]";
        var parsed = TranslationList.Parse("T04A-001", payload);
        Assert.True(parsed.StructuralValid); Assert.Equal(4, parsed.Candidates.Count);
        Assert.Equal("  throw  ", parsed.Candidates[0].OriginalText); Assert.Equal("throw", parsed.Candidates[0].NormalizedText);
        Assert.Single(parsed.Transformations); Assert.Equal(new[] { 4 }, parsed.NormalizedDuplicateIndices);
        Assert.Equal(parsed.Candidates, TranslationList.Parse("T04A-001", payload).Candidates);
    }
    [Fact]
    public async Task ExactlyOneProducerCallPerObservationAndOnlyCanonicalInfinitiveReachesProvider()
    {
        var requests = new List<(string Path, JsonNode Body)>(); var responseNumber = 0;
        using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1)); var store = Store();
        using var http = new HttpClient(new Handler(async (request, token) =>
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!;
            requests.Add((request.RequestUri!.AbsolutePath, body));
            return Reply(request.RequestUri.AbsolutePath.EndsWith("input_tokens", StringComparison.Ordinal)
                ? "{\"object\":\"response.input_tokens\",\"input_tokens\":100}" : Payload(++responseNumber == 1 ? "[\"throw\"]" : "[\"cast\"]"));
        }));
        var producer = new TranslationOnlyClient(http, () => "synthetic-test", Profile, ledger, store);
        var first = await producer.GenerateAsync(Identity(), default); var second = await producer.GenerateAsync(Identity(2), default);
        Assert.Equal(4, requests.Count); Assert.Equal(2, requests.Count(r => r.Path == "/v1/responses"));
        Assert.Equal("throw", first.Candidates.Single().OriginalText); Assert.Equal("cast", second.Candidates.Single().OriginalText);
        Assert.All(requests, r =>
        {
            Assert.Equal("werfen", r.Body["input"]!.GetValue<string>());
            Assert.Equal(TranslationOnlyContract.Prompt, r.Body["instructions"]!.GetValue<string>());
            Assert.Null(r.Body["prompt_cache_options"]); Assert.Null(r.Body["tools"]);
            Assert.DoesNotContain("warf", r.Body.ToJsonString());
            Assert.DoesNotContain("candidateId", r.Body.ToJsonString());
        });
        Assert.Equal(.0004m, producer.Attempts[1].ActualUsd); Assert.Equal(20, producer.Attempts[1].ReasoningTokens);
        Assert.Equal(4, Directory.GetFiles(store.DirectoryPath, "*.request.json").Length);
        Assert.Equal(4, Directory.GetFiles(store.DirectoryPath, "*.accounting.json").Length);
    }
    [Theory]
    [InlineData("timeout")][InlineData("missing_usage")][InlineData("wrong_model")]
    public async Task UnknownBillingStopsFurtherDispatchAndPreservesReservation(string failure)
    {
        var physical = 0; using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1));
        var node = JsonNode.Parse(Payload("[\"throw\"]"))!;
        if (failure == "missing_usage") node.AsObject().Remove("usage");
        if (failure == "wrong_model") node["model"] = "other";
        using var http = new HttpClient(new Handler((_, _) =>
        {
            if (++physical == 1) return Task.FromResult(Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}"));
            if (failure == "timeout") throw new TaskCanceledException();
            return Task.FromResult(Reply(node.ToJsonString()));
        }));
        var producer = new TranslationOnlyClient(http, () => "synthetic-test", Profile, ledger, Store());
        await Assert.ThrowsAnyAsync<Exception>(() => producer.GenerateAsync(Identity(), default));
        var last = producer.Attempts.Last(); Assert.Equal("unknown", last.State); Assert.Null(last.ActualUsd); Assert.True(last.ReservedUsd > 0);
        await Assert.ThrowsAsync<BenchmarkException>(() => producer.GenerateAsync(Identity(2), default));
        Assert.Equal(2, physical);
    }
    [Fact]
    public async Task InvalidContentKeepsKnownBillingAndDoesNotTriggerRepairOrVerifier()
    {
        var count = 0; using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1));
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(Reply(++count == 1
            ? "{\"object\":\"response.input_tokens\",\"input_tokens\":100}" : Payload("[\"throw\",42]")))));
        var producer = new TranslationOnlyClient(http, () => "synthetic-test", Profile, ledger, Store());
        var result = await producer.GenerateAsync(Identity(), default);
        Assert.False(result.StructuralValid); Assert.Equal(2, result.Candidates.Count); Assert.Equal(2, count);
        Assert.Equal("settled", producer.Attempts.Last().State); Assert.True(ledger.Remaining > 0);
    }
    [Fact]
    public async Task CalibrationHasTenWarmupsAndOneHundredFullRetrievalsAndRetainsFailure()
    {
        var queries = new List<string>(); var saved = new List<CalibrationObservation>();
        var rows = await TranslationOnlyCalibration.MeasureAsync("gehen", "geht", (q, _) =>
        {
            queries.Add(q); if (queries.Count == 15) throw new InvalidOperationException("synthetic retrieval failure");
            return Task.FromResult(new CalibrationShape("gehen", 5, 1, q == "geht" ? 1 : 0));
        }, row => { saved.Add(row); return Task.CompletedTask; }, default);
        Assert.Equal(110, rows.Count); Assert.Equal(10, rows.Count(r => r.Warmup)); Assert.Equal(55, queries.Count(q => q == "geht"));
        Assert.Equal(50, rows.Count(r => !r.Warmup && r.QueryType == "lemma")); Assert.Equal(rows, saved);
        var stats = TranslationOnlyCalibration.Statistics(rows.Where(r => !r.Warmup));
        Assert.Equal(99, stats.Successful); Assert.Equal(1, stats.Failed); Assert.NotNull(stats.MedianMs);
    }
    [Fact]
    public void CalibrationRejectsUnauthorizedTargetsBeforeConnectionAndEnforcesReadOnlySettings()
    {
        var approval = new ReadOnlyCalibrationApproval(Guid.NewGuid(), "localhost", 5432, "synthetic_database", "test",
            DateTime.UtcNow.AddHours(1), true);
        var settings = approval.Settings("Host=localhost;Port=5432;Database=synthetic_database;Username=test");
        Assert.False(settings.Pooling); Assert.False(settings.Multiplexing); Assert.Contains("default_transaction_read_only=on", settings.Options);
        Assert.Throws<BenchmarkException>(() => (approval with { AllowReadOnly = false }).Settings(settings.ConnectionString));
        Assert.Throws<BenchmarkException>(() => (approval with { Database = "other" }).Settings(settings.ConnectionString));
        Assert.Throws<BenchmarkException>(() => (approval with { ExpiresAtUtc = DateTime.UtcNow.AddHours(-1) }).Settings(settings.ConnectionString));
    }
    [Fact]
    public async Task UnknownFirstObservationLeavesRemainingSlotsExplicitlyUnstartedAndDurable()
    {
        using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1)); var count = 0; var store = Store();
        using var http = new HttpClient(new Handler((_, _) =>
        {
            if (++count == 1) return Task.FromResult(Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}"));
            throw new TaskCanceledException();
        }));
        var producer = new TranslationOnlyClient(http, () => "synthetic-test", Profile, ledger, store);
        var statistics = new CalibrationStatistics(100, 0, 1, 1, 1, 1, 1, 0);
        var calibration = new TranslationCalibration("lexiloop-database-retrieval-calibration-v1", DateTime.UtcNow, new { synthetic = true },
            "gehen", "geht", "synthetic only", 1, [], statistics, statistics, statistics, true, "synthetic");
        var rows = await TranslationOnlyRunner.RunAsync(new("lexiloop-translation-only-v1", "test04a-without-verifier",
            Enumerable.Range(1, 80).Select(Identity).ToArray()), calibration, producer, ledger, store, default);
        Assert.Equal(80, rows.Count); Assert.Equal(79, rows.Count(r => r.Status == "unstarted")); Assert.Equal(2, count);
        Assert.True(File.Exists(Path.Combine(store.DirectoryPath, "T04A-001.initialized.json")));
        Assert.True(File.Exists(Path.Combine(store.DirectoryPath, "T04A-001.completed.json")));
        Assert.False(File.Exists(Path.Combine(store.DirectoryPath, "T04A-002.initialized.json")));
        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync("T04A-001.completed.json", new { overwrite = true }));
    }
    [Fact]
    public void FrozenMappingChecksAllEightyCoordinatesAndNeverUsesInflectedInputForGeneration()
    {
        var verbs = Enumerable.Range(1, 20).Select(i => new { id = $"V{i:00}", submittedLemmaQuery = "query" + i,
            form = "form" + i, canonicalLemma = "lemma" + i }).ToArray();
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(new { verbs }));
        var observations = new List<TranslationOnlyIdentity>();
        for (var rep = 1; rep <= 2; rep++) foreach (var verb in verbs) foreach (var kind in new[] { "lemma", "form" })
        {
            var n = observations.Count + 1;
            observations.Add(new(n, $"T04A-{n:000}", verb.id, kind == "lemma" ? verb.submittedLemmaQuery : verb.form, kind, rep, verb.canonicalLemma));
        }
        var plan = new TranslationOnlyPlan("lexiloop-translation-only-v1", "test04a-without-verifier", observations);
        plan.Validate(reference.RootElement);
        Assert.All(observations.GroupBy(o => o.VerbId), g => Assert.Single(g.Select(o => TranslationOnlyContract.Request(o.CanonicalInfinitive, Profile)["input"]!.GetValue<string>()).Distinct()));
        Assert.Throws<BenchmarkException>(() => (plan with { Observations = observations.Select(o => o.Order == 2 ? o with { CanonicalInfinitive = o.OriginalQuery } : o).ToArray() }).Validate(reference.RootElement));
        Assert.Throws<BenchmarkException>(() => (plan with { Observations = observations.AsEnumerable().Reverse().ToArray() }).Validate(reference.RootElement));
    }
    [Fact]
    public async Task BudgetShortfallNeverDispatchesGenerationAndImplicitCachedUsageIsNotDoubleCharged()
    {
        using var tiny = new BenchmarkLedger(.000001m, DateTime.UtcNow.AddHours(1)); var count = 0;
        using var http = new HttpClient(new Handler((_, _) => { count++; return Task.FromResult(Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}")); }));
        var producer = new TranslationOnlyClient(http, () => "synthetic-test", Profile, tiny, Store());
        await Assert.ThrowsAsync<BenchmarkException>(() => producer.GenerateAsync(Identity(), default));
        Assert.Equal(1, count); Assert.DoesNotContain(producer.Attempts, a => a.Kind == "generation");
        var payload = JsonNode.Parse(Payload("[\"throw\"]"))!; payload["usage"]!["input_tokens_details"]!["cached_tokens"] = 50;
        using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1)); count = 0;
        using var cachedHttp = new HttpClient(new Handler((_, _) => Task.FromResult(Reply(++count == 1
            ? "{\"object\":\"response.input_tokens\",\"input_tokens\":100}" : payload.ToJsonString()))));
        var cached = new TranslationOnlyClient(cachedHttp, () => "synthetic-test", Profile, ledger, Store());
        await cached.GenerateAsync(Identity(), default);
        Assert.Equal(.000305m, cached.Attempts.Last().ActualUsd); Assert.Equal(50, cached.Attempts.Last().CachedInputTokens);
        Assert.Throws<BenchmarkException>(() => new TranslationOnlyApproval(Guid.NewGuid(), "test04a-without-verifier", 6,
            DateTime.UtcNow.AddHours(1), true).Validate(DateTime.UtcNow));
    }
    private static string Payload(string content) => new JsonObject
    {
        ["model"] = "synthetic-model", ["status"] = "completed", ["service_tier"] = "default",
        ["usage"] = new JsonObject { ["input_tokens"] = 100, ["output_tokens"] = 20, ["total_tokens"] = 120,
            ["input_tokens_details"] = new JsonObject { ["cached_tokens"] = 0 },
            ["output_tokens_details"] = new JsonObject { ["reasoning_tokens"] = 20 } },
        ["output"] = new JsonArray(new JsonObject { ["type"] = "message", ["phase"] = "final_answer",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = content }) })
    }.ToJsonString();
    private static HttpResponseMessage Reply(string payload) => new(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
