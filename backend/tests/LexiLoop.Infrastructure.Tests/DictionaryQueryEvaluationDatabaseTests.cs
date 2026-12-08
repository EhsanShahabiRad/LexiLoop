using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Evaluation;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Infrastructure.Tests;

[CollectionDefinition("Query evaluation PostgreSQL", DisableParallelization = true)]
public sealed class DictionaryQueryEvaluationCollection { }

[Collection("Query evaluation PostgreSQL")]
public sealed class DictionaryQueryEvaluationDatabaseTests
{
    [DictionaryPostgresFact]
    public async Task NewSnapshotsActuallyUseTwentyEightTablesWithoutChangingLegacySnapshots()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var legacy = await database.CreateSnapshotAsync(reference, test, "cold", DateTime.UtcNow);
        var cold = await database.CreateQuerySnapshotAsync(reference, test, "cold", DateTime.UtcNow);
        var loaded = await database.CreateQuerySnapshotAsync(reference, test, "preloaded_usable", DateTime.UtcNow);
        Assert.Equal(22, (await legacy.DescribeAsync(test.Id, "cold", default)).Tables);
        Assert.Equal(28, (await cold.DescribeAsync(test.Id, "cold", default)).Tables);
        Assert.Equal(0, (await cold.DescribeAsync(test.Id, "cold", default)).Lexemes);
        Assert.Equal(28, (await loaded.DescribeAsync(test.Id, "preloaded_usable", default)).Tables);
        await using var db = new LexiLoopDbContext(loaded.Options);
        var lookup = new EfDictionaryLookupService(db, new FakeCurrentUserService());
        var matches = await lookup.FindAsync(new("gehen", "de", "de", "en", "de-verb-v1", DateTime.UtcNow));
        var actual = await DictionaryEvaluationProjection.ReadAsync(db, new("gehen", "de", "de", "en", "found", matches));
        var score = SyntheticEvaluationReference.Score(reference, test, "preloaded_usable", actual);
        Assert.True(score.Usable);
        Assert.All(score.Metrics.Values, item => Assert.Equal(100m, item.PrecisionPercent));
        Assert.Empty(await db.DictionaryQueryOperations.ToArrayAsync());
        Assert.Equal(0, await loaded.PersonalRowsAsync(default));
    }

    [DictionaryPostgresFact]
    public async Task QueryRunnerHostsCurrentControllersWorkerProviderAndDurableLedger()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var target = await database.CreateQuerySnapshotAsync(reference, test, "cold", DateTime.UtcNow);
        var clock = new Clock();
        var budget = new OpenAiDictionaryRunBudget(1m);
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new Handler()), () => "synthetic-evaluation-test");
        await using var app = EvaluationCommand.BuildQueryApplication(target, budget, new(clock),
            fakeTransport: transport, timeProvider: clock);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await app.Services.GetRequiredService<DictionaryQueryDispatchGate>().InitializeAsync(
                scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
                app.Services.GetRequiredService<IDictionaryQueryAllocation>(), app.Services.GetRequiredService<OpenAiDictionaryCallLimiter>(), default);
            await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionStore>().FindAsync(
                new("gehen", "de", "de", "en", "de-verb-v1", clock.UtcNow), default);
            await scope.ServiceProvider.GetRequiredService<IDictionaryAiIdentityRuntimeStore>().DiscoverIdentityAsync(test.Request!, default);
        }
        clock.Now = clock.Now.AddSeconds(61);
        await app.StartAsync();
        using var client = new HttpClient
        {
            BaseAddress = new(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()),
            Timeout = TimeSpan.FromSeconds(75)
        };
        try
        {
            using var post = await client.PostAsJsonAsync("/api/dictionary/resolve", test.Request);
            Assert.Equal(HttpStatusCode.OK, post.StatusCode);
            var body = await post.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
            Assert.Equal("go", Assert.Single(Assert.Single(Assert.Single(body!.Matches).Lexeme.Senses).Translations).TranslationText);
            await using var db = new LexiLoopDbContext(target.Options);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (await db.DictionaryQueryOperations.AnyAsync(item => item.ExecutionState != DictionaryQueryExecutionState.Closed, timeout.Token))
                await Task.Delay(50, timeout.Token);
            var trace = await DictionaryQueryEvaluationTrace.ReadAsync(target, test.Id, "cold", 0, 1,
                (int)post.StatusCode, body.Status, body.Matches.Count, default);
            Assert.Equal(28, trace.Tables);
            Assert.Equal(12, trace.Attempts.Count);
            Assert.Equal(6, trace.ProviderUsage.Count);
            Assert.All(trace.Attempts, item => Assert.Equal("Settled", item.State));
            Assert.Empty(trace.SafetyFailures);
            Assert.Equal(0, trace.PersonalRows);
            Assert.True(trace.CanonicalRows > 0);
            Assert.Equal(0, budget.Current.UnknownReservations);
            using var lookup = await client.GetAsync("/api/dictionary/lookup?sourceLanguage=de&targetLanguage=en&text=gehen");
            Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
            Assert.Equal(12, await db.DictionaryQueryAttempts.CountAsync());
        }
        finally { await app.StopAsync(); }
    }

    private sealed class Clock : TimeProvider, IDateTimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public DateTime UtcNow => Now.UtcDateTime;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Handler : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal))
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            var outer = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!;
            var input = JsonNode.Parse(outer["input"]!.GetValue<string>())!;
            var schema = input["schemaVersion"]!.GetValue<string>();
            var stage = input["stage"]!.GetValue<string>();
            object result;
            if (schema == DictionaryAiCoreQualityContract.SchemaVersion)
                result = new DictionaryAiCoreQualityResult(schema, stage, "completed",
                    new(input["candidates"]!.AsArray().Select(item => new DictionaryAiCoreQualityAssessment(
                        item!["reference"]!.GetValue<string>(), "pass", [], null)).ToArray()), [], null);
            else if (schema == DictionaryQueryDiscoveryContract.SchemaVersion)
                result = new DictionaryQueryDiscoveryResult(schema, stage, "completed",
                    new("word", "page_1", 1, "exhausted", [new("gehen", "verb", "word", "headword",
                        "gehen", "candidate_1", null, new("de-verb-lexical-identity-v1", "simple"))]), [], null);
            else
            {
                var senses = input["existingData"]!["senses"]!.AsArray();
                var senseRefs = senses.Select(item => item!["reference"]!.GetValue<string>()).ToArray();
                var translationRefs = senses.SelectMany(item => item!["translations"]!.AsArray())
                    .Select(item => item!["reference"]!.GetValue<string>()).ToArray();
                result = (schema == DictionaryAiIdentityContract.CoverageSchema || schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion)
                    ? new DictionaryCoreCoverageResult(schema, stage, "completed",
                        new("assessed", senseRefs, [], translationRefs, []), [], null)
                    : stage == "sense_inventory"
                        ? new DictionaryAiSenseInventoryResult(schema, stage, "completed",
                            new([], [new("sich bewegen", "de", null, null, null)]), [], null)
                        : new DictionaryAiTranslationCompletionResult(schema, stage, "completed",
                            new([], [new(senseRefs.Single(), "go", "en", null, null, null)]), [], null);
            }
            if (schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion && result is DictionaryCoreCoverageResult legacy)
                result = new DictionaryCoreCoverageDiagnosticResult(schema, stage, legacy.Status, legacy.Data,
                    legacy.CorrectionProposals, legacy.ReasonCode, null);
            return Reply(JsonSerializer.Serialize(new
            {
                id = "synthetic-response", @object = "response", model = "gpt-6-luna", status = "completed",
                error = (object?)null, incomplete_details = (object?)null,
                output = new[] { new { type = "message", role = "assistant", status = "completed",
                    content = new[] { new { type = "output_text", text = JsonSerializer.Serialize(result, result.GetType(), Json) } } } },
                usage = new { input_tokens = 100, output_tokens = 10, total_tokens = 110,
                    output_tokens_details = new { reasoning_tokens = 0 } }
            }, Json));
        }

        private static HttpResponseMessage Reply(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };
    }
}
