using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Api.Tests;

[CollectionDefinition("Query PostgreSQL HTTP integration", DisableParallelization = true)]
public sealed class DictionaryQueryHttpCollection { }

[Collection("Query PostgreSQL HTTP integration")]
public sealed class DictionaryQueryPostgresHttpTests
{
    [VerbFlowPostgresFact]
    public async Task CurrentPostRunsTheRegisteredWorkerProviderLedgerAndCanonicalRereadTogether()
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        await using var initial = database.Open();
        var handler = new ProviderHandler();
        var clock = new Clock();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = Path.GetTempPath(),
            ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
        });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LexiLoopDb"] = initial.Database.GetConnectionString()
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddSingleton(new OpenAiDictionaryCallLimiter(clock));
        builder.Services.AddSingleton(new OpenAiDictionaryRunBudget(1m));
        builder.Services.AddSingleton<IDictionaryQueryAllocation>(provider =>
            new OpenAiDictionaryQueryAllocation(provider.GetRequiredService<OpenAiDictionaryRunBudget>(), true));
        builder.Services.AddSingleton(new OpenAiDictionaryTransport(new HttpClient(handler), () => "synthetic-http-test"));
        builder.Services.AddInfrastructure(builder.Configuration, Path.GetTempPath());
        builder.Services.Replace(ServiceDescriptor.Singleton<IDateTimeProvider>(clock));
        builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryQueryRuntimePolicy(true)));
        builder.Services.Replace(ServiceDescriptor.Scoped(provider => new OpenAiDictionaryProvider(
            provider.GetRequiredService<OpenAiDictionaryTransport>(), provider.GetRequiredService<OpenAiDictionaryCallLimiter>(),
            provider.GetServices<IDictionaryAiWorkAuthorizer>(), true, clock,
            provider.GetRequiredService<OpenAiDictionaryRunBudget>())));
        builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
        await using var app = builder.Build();
        app.MapControllers();
        await using (var warm = app.Services.CreateAsyncScope())
        {
            Assert.False(await app.Services.GetRequiredService<DictionaryQueryDispatchGate>().InitializeAsync(
                warm.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
                app.Services.GetRequiredService<IDictionaryQueryAllocation>(), app.Services.GetRequiredService<OpenAiDictionaryCallLimiter>(), default));
            await warm.ServiceProvider.GetRequiredService<IDictionaryResolutionStore>().FindAsync(
                new("gehen", "de", "de", "en", "de-verb-v1", clock.UtcNow), default);
            await warm.ServiceProvider.GetRequiredService<IDictionaryAiIdentityRuntimeStore>().DiscoverIdentityAsync(
                new("gehen", "de", "de", "en"), default);
        }
        clock.Now = clock.Now.AddSeconds(61);
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new(address), Timeout = TimeSpan.FromSeconds(75) };
        try
        {
            using var response = await client.PostAsJsonAsync("/api/dictionary/resolve",
                new DictionaryResolutionRequest("gehen", "de", "de", "en"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
            var match = Assert.Single(body!.Matches);
            Assert.Equal("resolved", body.Status);
            Assert.Equal("gehen", match.Word.Text);
            Assert.Equal("go", Assert.Single(Assert.Single(match.Lexeme.Senses).Translations).TranslationText);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (await initial.DictionaryQueryOperations.AnyAsync(item =>
                item.ExecutionState != Domain.Models.Dictionary.DictionaryQueryExecutionState.Closed, timeout.Token))
                await Task.Delay(50, timeout.Token);
            Assert.Equal(12, await initial.DictionaryQueryAttempts.CountAsync(timeout.Token));
            Assert.All(await initial.DictionaryQueryAttempts.ToArrayAsync(timeout.Token),
                item => Assert.Equal(Domain.Models.Dictionary.DictionaryQueryAttemptState.Settled, item.State));
            Assert.Equal(6, handler.GenerationCalls);
            Assert.Empty(await initial.Users.ToArrayAsync(timeout.Token));
            Assert.Empty(await initial.UserMeanings.ToArrayAsync(timeout.Token));
            var calls = handler.GenerationCalls;
            using var lookup = await client.GetAsync("/api/dictionary/lookup?sourceLanguage=de&targetLanguage=en&text=gehen");
            Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
            Assert.Equal(calls, handler.GenerationCalls);
            using var hit = await client.PostAsJsonAsync("/api/dictionary/resolve",
                new DictionaryResolutionRequest("gehen", "de", "de", "en"));
            Assert.Equal(HttpStatusCode.OK, hit.StatusCode);
            Assert.Equal(calls, handler.GenerationCalls);
            Assert.Equal(1, await initial.DictionaryQueryOperations.CountAsync(timeout.Token));
        }
        finally { await app.StopAsync(); }
    }

    private sealed class Clock : TimeProvider, IDateTimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public DateTime UtcNow => Now.UtcDateTime;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ProviderHandler : HttpMessageHandler
    {
        private int generations;
        internal int GenerationCalls => Volatile.Read(ref generations);
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal))
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            Interlocked.Increment(ref generations);
            var outer = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!;
            var body = JsonNode.Parse(outer["input"]!.GetValue<string>())!;
            var schema = body["schemaVersion"]!.GetValue<string>();
            var stage = body["stage"]!.GetValue<string>();
            object result;
            if (schema == DictionaryAiCoreQualityContract.SchemaVersion)
                result = new DictionaryAiCoreQualityResult(schema, stage, "completed",
                    new(body["candidates"]!.AsArray().Select(item => new DictionaryAiCoreQualityAssessment(
                        item!["reference"]!.GetValue<string>(), "pass", [], null)).ToArray()), [], null);
            else if (schema == DictionaryQueryDiscoveryContract.SchemaVersion)
                result = new DictionaryQueryDiscoveryResult(schema, stage, "completed",
                    new("word", "page_1", 1, "exhausted",
                        [new("gehen", "verb", "word", "headword", "gehen", "candidate_1", null,
                            new("de-verb-lexical-identity-v1", "simple"))]), [], null);
            else
            {
                var senses = body["existingData"]!["senses"]!.AsArray();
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
            var payload = JsonSerializer.Serialize(result, result.GetType(), Json);
            return Reply(JsonSerializer.Serialize(new
            {
                id = "synthetic-response", @object = "response", model = outer["model"]!.GetValue<string>(), status = "completed",
                error = (object?)null, incomplete_details = (object?)null,
                output = new[] { new { type = "message", role = "assistant", status = "completed",
                    content = new[] { new { type = "output_text", text = payload } } } },
                usage = new { input_tokens = 100, output_tokens = 10, total_tokens = 110,
                    output_tokens_details = new { reasoning_tokens = 0 } }
            }, Json));
        }

        private static HttpResponseMessage Reply(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
