using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Research.Evaluation;
using LexiLoop.Research.PairedTranslationVerification;

namespace LexiLoop.PairedTranslationVerification.Tests;

public sealed class PairedTests
{
    private static readonly BenchmarkModelProfile Profile = new("gpt-6.2-sol", "medium", 2, 10, 75, 4096) { CachedInputUsdPerMillion = .1m, CacheWrite30mUsdPerMillion = 2.5m };
    private static readonly JsonElement Schema = JsonDocument.Parse("""{"type":"object","properties":{"decisions":{"type":"array","items":{"type":"object","properties":{"candidateId":{"type":"string"},"verdict":{"type":"string","enum":["pass","review","reject"]}},"required":["candidateId","verdict"],"additionalProperties":false}}},"required":["decisions"],"additionalProperties":false}""").RootElement.Clone();
    private static PairedObservation Original(int n = 1) => new(new(n, $"T04A-{n:000}", "V01", n % 2 == 0 ? "bastelst" : "basteln", n % 2 == 0 ? "form" : "lemma", n > 40 ? 2 : 1, "basteln"), 100, .001m, 88, 41, [new($"T04A-{n:000}:C0001", " to craft "), new($"T04A-{n:000}:C0002", "to tinker")]);
    private static string Temp() { var p = Path.Combine(Path.GetTempPath(), "lexiloop-test04b-unit-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p); return p; }
    private static DecisionOutput Parse(string text) => DecisionOutput.Parse(Original().Candidates, text);
    [Fact] public void ReorderedDecisionsRetainOriginalExactStringsAndOrder()
    {
        var r = Parse("""{"decisions":[{"candidateId":"T04A-001:C0002","verdict":"pass"},{"candidateId":"T04A-001:C0001","verdict":"pass"}]}""");
        Assert.True(r.StructuralValid); Assert.Equal(Original().Candidates, r.Retained(Original().Candidates)); Assert.Equal(" to craft ", r.Retained(Original().Candidates)[0].OriginalText);
    }
    [Theory]
    [InlineData("{\"decisions\":[]}")]
    [InlineData("{\"decisions\":[{\"candidateId\":\"unknown\",\"verdict\":\"pass\"}]}")]
    [InlineData("{\"decisions\":[{\"candidateId\":\"T04A-001:C0001\",\"verdict\":\"pass\"},{\"candidateId\":\"T04A-001:C0001\",\"verdict\":\"review\"}]}")]
    [InlineData("{\"decisions\":[{\"candidateId\":\"T04A-001:C0001\",\"verdict\":\"pass\",\"translation\":\"replacement\"}]}")]
    [InlineData("{\"decisions\":[{\"candidateId\":\"T04A-001:C0001\",\"verdict\":\"correct\"}]}")]
    [InlineData("{\"decisions\":[],\"decisions\":[]}")]
    [InlineData("not JSON")]
    public void InvalidBindingsAreNotRepairedOrPublished(string text) { var r = Parse(text); Assert.False(r.StructuralValid); Assert.Empty(r.Retained(Original().Candidates)); Assert.Equal(text, r.OriginalPayload); }
    [Fact] public void ReviewAndRejectProduceAValidEmptyVerifiedList()
    {
        var r = Parse("""{"decisions":[{"candidateId":"T04A-001:C0001","verdict":"review"},{"candidateId":"T04A-001:C0002","verdict":"reject"}]}""");
        Assert.True(r.StructuralValid); Assert.Empty(r.Retained(Original().Candidates)); Assert.Equal(2, r.Decisions.Count);
    }
    [Fact] public void InputContainsOnlyCanonicalInfinitiveExactCandidatesAndIds()
    {
        var o = Original(2); var body = PairedContract.Request(o, Profile, "frozen prompt", Schema); var input = JsonNode.Parse(body["input"]!.GetValue<string>())!.AsObject();
        Assert.Equal(new[] { "canonicalInfinitive", "candidates" }, input.Select(x => x.Key)); Assert.Equal("basteln", input["canonicalInfinitive"]!.GetValue<string>());
        Assert.DoesNotContain("bastelst", body.ToJsonString()); Assert.DoesNotContain("reference", body.ToJsonString()); Assert.DoesNotContain("concept", body.ToJsonString());
        Assert.Equal(" to craft ", input["candidates"]![0]!["originalText"]!.GetValue<string>()); Assert.Null(body["prompt_cache_options"]); Assert.True(body["text"]!["format"]!["strict"]!.GetValue<bool>());
    }
    [Fact] public void FreshGrantCannotReuseProducerPlanOrBroadenLimits()
    {
        var now = DateTime.UtcNow; var a = new PairedApproval(Guid.NewGuid(), "test04b-paired-verifier", 5, now, now.AddHours(4), true, 80, false, false); a.Validate(now);
        foreach (var bad in new[] { a with { PlanId = "test04a-without-verifier" }, a with { MaximumUsd = 6 }, a with { ExpiresAtUtc = now.AddHours(5) }, a with { AllowDatabase = true }, a with { AllowNewTranslations = true }, a with { AllowPaidVerifier = false }, a with { MaximumVerifierOperations = 81 } }) Assert.Throws<BenchmarkException>(() => bad.Validate(now));
    }
    [Fact] public async Task StoreRefusesOverwrite()
    {
        var dir = Temp(); var store = new TranslationOnlyStore(dir); await store.SaveAsync("immutable.json", new { n = 1 }); await Assert.ThrowsAsync<IOException>(() => store.SaveAsync("immutable.json", new { n = 2 })); Assert.Contains("1", await File.ReadAllTextAsync(Path.Combine(dir, "immutable.json")));
    }
    [Fact] public async Task EightyIndependentVerificationsPreserveAllObservationBoundaries()
    {
        var (rows, fake, _, directory) = await Run(); Assert.Equal(80, rows.Count); Assert.All(rows, r => Assert.Equal("available", r.Status)); Assert.Equal(160, fake.Requests.Count);
        Assert.Equal(160, rows.Sum(r => r.Attempts.Count)); Assert.All(rows.SelectMany(r => r.Attempts), a => Assert.Contains(a.Kind, new[] { "count", "verification" }));
        Assert.All(rows, r => { Assert.Equal(14.36975, r.DatabaseRetrievalMs); Assert.Equal(114.36975, r.WithoutVerifierMs); Assert.Equal(r.WithoutVerifierMs + r.VerificationStageMs, r.WithVerifierMs); Assert.True(File.Exists(Path.Combine(directory, r.Original.Identity.Id + ".completed.json"))); });
        Assert.Equal(80, rows.Select(r => r.Original.Identity.Id).Distinct().Count());
    }
    [Fact] public async Task CompletedAllReviewIsEmptyNotFailure() { var (r, _, _, _) = await Run("review"); Assert.All(r, s => { Assert.Equal("verified_empty", s.Status); Assert.Null(s.Failure); }); }
    [Fact] public async Task KnownUsageInvalidContentContinuesWithoutRegeneration()
    {
        var (r, fake, _, _) = await Run("invalid"); Assert.All(r, s => { Assert.Equal("failed", s.Status); Assert.All(s.Attempts, a => Assert.Equal("settled", a.State)); }); Assert.Equal(160, fake.Requests.Count);
    }
    [Fact] public async Task UnknownBillingStopsAndPreservesUnstartedWithoutRetry()
    {
        var (r, fake, _, _) = await Run("http_failure"); Assert.Equal("failed", r[0].Status); Assert.All(r.Skip(1), s => Assert.Equal("unstarted", s.Status)); Assert.Equal(2, fake.Requests.Count); var a = Assert.Single(r.SelectMany(s => s.Attempts), a => a.Kind == "verification"); Assert.Equal("unknown", a.State); Assert.Null(a.ActualUsd); Assert.True(a.ReservedUsd > 0);
    }
    [Fact] public async Task CountFailureStopsBeforeAnyVerification()
    {
        var (r, fake, _, _) = await Run("count_failure"); Assert.Single(fake.Requests); Assert.All(r.Skip(1), s => Assert.Equal("unstarted", s.Status)); Assert.DoesNotContain(r.SelectMany(s => s.Attempts), a => a.Kind == "verification");
    }
    [Fact] public async Task CachedInputDiscountDoesNotDoubleChargeReasoning()
    {
        var (r, _, _, _) = await Run("cached"); var v = r[0].Attempts.Single(a => a.Kind == "verification"); Assert.Equal(4, v.ReasoningTokens); Assert.Equal(10, v.OutputTokens); Assert.Equal(20, v.CachedInputTokens); Assert.Equal((80m * 2 + 20m * .1m + 10m * 10) / 1000000m, v.ActualUsd);
    }
    private static async Task<(IReadOnlyList<PairedSample> rows, Fake fake, TranslationOnlyStore store, string directory)> Run(string outcome = "pass")
    {
        var dir = Temp(); var store = new TranslationOnlyStore(dir); using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddMinutes(2)); var fake = new Fake(outcome);
        using var http = new HttpClient(new PairedAdmissionHandler(fake, ledger, store)); var client = new PairedClient(http, () => "fake-key", Profile, ledger, store, "frozen prompt", Schema);
        var selection = new PairedSelection("test04b-paired-selection-v1", "test04b-paired-verifier", "synthetic", 14.36975, Enumerable.Range(1, 80).Select(n => Original(n)).ToArray());
        var rows = await PairedRunner.RunAsync(selection, client, ledger, store, CancellationToken.None); return (rows, fake, store, dir);
    }
    private sealed class Fake(string outcome) : HttpMessageHandler
    {
        public List<JsonObject> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!.AsObject(); Requests.Add(body);
            if (request.RequestUri!.AbsolutePath.EndsWith("input_tokens")) return Json(outcome == "count_failure" ? "{}" : "{\"object\":\"response.input_tokens\",\"input_tokens\":100}");
            if (outcome == "http_failure") return new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("omitted") };
            var candidates = JsonNode.Parse(body["input"]!.GetValue<string>())!["candidates"]!.AsArray();
            var decisions = new JsonArray(candidates.Select(c => (JsonNode)new JsonObject { ["candidateId"] = c!["candidateId"]!.GetValue<string>(), ["verdict"] = outcome == "review" ? "review" : "pass" }).ToArray());
            var payload = outcome == "invalid" ? "{\"decisions\":[]}" : new JsonObject { ["decisions"] = decisions }.ToJsonString();
            return Json(JsonSerializer.Serialize(new { model = "gpt-6.2-sol", status = "completed", service_tier = "default", usage = new { input_tokens = 100, output_tokens = 10, total_tokens = 110, output_tokens_details = new { reasoning_tokens = 4 }, input_tokens_details = new { cached_tokens = outcome == "cached" ? 20 : 0 } }, output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = payload } } } } }));
        }
        private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    }

    [Fact] public async Task SourceFreezeRejectsEmptyDuplicateTraversalOrMissingRequiredEntries()
    {
        var root = Temp(); var file = Path.Combine(root, "freeze.json");
        async Task Check(object[] entries, string[]? required = null)
        {
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new { files = entries }));
            await Assert.ThrowsAsync<BenchmarkException>(() => PairedProgram.VerifyFreeze(root, file, requiredPaths: required));
        }
        await Check([]);
        var item = new { path = "source.txt", contentBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("original")) };
        await File.WriteAllTextAsync(Path.Combine(root, "source.txt"), "original");
        await Check([item, item]);
        await Check([new { path = "../outside.txt", contentBase64 = "" }]);
        await Check([item], ["missing-required.txt"]);
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new { files = new[] { item } }));
        await PairedProgram.VerifyFreeze(root, file, expectedCount: 1, requiredPaths: ["source.txt"]);
        await Assert.ThrowsAsync<BenchmarkException>(() => PairedProgram.VerifyFreeze(root, file, expectedCount: 2));
        await File.WriteAllTextAsync(Path.Combine(root, "source.txt"), "changed");
        await Assert.ThrowsAsync<BenchmarkException>(() => PairedProgram.VerifyFreeze(root, file));
    }
}
