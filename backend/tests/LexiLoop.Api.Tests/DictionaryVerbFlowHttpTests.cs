using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryVerbFlowHttpTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [VerbFlowPostgresTheory]
    [InlineData("gehen", "de", "headword")]
    [InlineData("geht", "de", "inflected_form")]
    [InlineData("go", "en", "reference_translation")]
    public async Task Usable_HTTP_hit_returns_before_assessment_then_aliases_reuse_committed_additions(
        string text, string language, string matchType)
    {
        var database = await SeedAsync();
        var state = new ProviderState { BlockCoverage = true, Additions = true };
        await using var host = await FlowHost.StartAsync(database, state, false, true, true);
        var first = await host.ResolveAsync(text, language).WaitAsync(TimeSpan.FromSeconds(10));
        var original = Assert.Single(first.Matches);
        Assert.Equal(matchType, original.MatchType);
        var originalSense = Assert.Single(original.Lexeme.Senses);
        var originalTranslation = Assert.Single(originalSense.Translations);
        Assert.Equal("go", originalTranslation.TranslationText);
        if (matchType == "inflected_form")
        {
            Assert.Single(original.MatchedFormIds);
        }
        await state.CoverageEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(state.CoverageRelease.Task.IsCompleted);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(index => host.ResolveAsync(index % 2 == 0 ? "geht" : "go", index % 2 == 0 ? "de" : "en")));
        Assert.All(concurrent, result =>
        {
            Assert.Equal(original.Lexeme.Id, Assert.Single(result.Matches).Lexeme.Id);
            Assert.Single(result.Matches[0].Lexeme.Senses);
        });
        await using (var db = database.Open())
        {
            Assert.Equal(1, await db.DictionaryAiWorkItems.CountAsync());
            Assert.Equal(1, await db.WordSenses.CountAsync());
            Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item => Assert.Null(item.LastReviewedAtUtc));
        }
        state.CoverageRelease.TrySetResult();
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded);
        var after = await host.ResolveAsync(text, language);
        var refreshed = Assert.Single(after.Matches);
        Assert.Equal(original.Word.Id, refreshed.Word.Id);
        Assert.Equal(original.Lexeme.Id, refreshed.Lexeme.Id);
        Assert.Equal(2, refreshed.Lexeme.Senses.Count);
        Assert.Contains(refreshed.Lexeme.Senses, sense => sense.Id == originalSense.Id
            && sense.Translations.Any(item => item.Id == originalTranslation.Id && item.TranslationText == "go"));
        Assert.Contains(refreshed.Lexeme.Senses, sense => sense.Translations.Any(item => item.TranslationText == "leave"));
        Assert.All(refreshed.Lexeme.ComponentStates, item => Assert.False(item.IsStale));
        Assert.Equal(new[] { DictionaryCoreCoverageContract.SchemaVersion }, state.Generations.ToArray());
        Assert.Equal(1, state.CountCalls);
        await using (var db = database.Open())
        {
            Assert.Equal(1, await db.DictionaryAiWorkItems.CountAsync());
            Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item =>
            {
                Assert.Equal(DictionaryComponentReviewStatus.AiReviewed, item.ReviewStatus);
                Assert.Equal(item.ContentRevision, item.ReviewedRevision);
                Assert.Equal(database.Clock.UtcNow.AddMonths(6), item.NextReviewAtUtc);
            });
            Assert.Equal(DictionarySourceKind.Generated, (await db.DictionarySources.SingleAsync()).Kind);
        }
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresTheory]
    [InlineData("empty")]
    [InlineData("identity")]
    [InlineData("sense")]
    [InlineData("unmapped_form")]
    public async Task Missing_core_HTTP_flow_counts_validates_persists_and_rereads_without_duplicate_identity(string context)
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        if (context != "empty")
        {
            await database.SeedAsync(context != "identity", context == "unmapped_form");
        }
        RoundClock(database);
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, true, false, true);
        var text = context == "unmapped_form" ? "geht" : "gehen";
        var result = await host.ResolveAsync(text);
        Assert.Equal("resolved", result.Status);
        var match = Assert.Single(result.Matches);
        Assert.Equal("gehen", match.Word.Text);
        Assert.Equal(context == "unmapped_form" ? "inflected_form" : "headword", match.MatchType);
        Assert.Single(match.Lexeme.Senses);
        var calls = state.Generations.ToArray();
        Assert.Equal(context is "empty" or "unmapped_form", calls.Contains(DictionaryAiQueryResolutionContract.SchemaVersion));
        Assert.Equal(context is "empty" or "identity", calls.Contains(DictionaryAiEnrichmentContract.SenseInventorySchemaVersion));
        Assert.Equal(context != "unmapped_form", calls.Contains(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion));
        Assert.Equal(calls.Length, state.CountCalls);
        await using (var db = database.Open())
        {
            var german = await db.Languages.SingleAsync(item => item.Code == "de");
            Assert.Equal(1, await db.WordLexemes.CountAsync(item => item.Word.LanguageId == german.Id));
            Assert.Equal(1, await db.WordSenses.CountAsync());
            Assert.Equal(1, await db.SenseTranslations.CountAsync());
            Assert.Equal(match.Lexeme.Id, (await db.WordSenses.SingleAsync()).WordLexemeId);
            Assert.All(await db.DictionaryAiWorkItems.ToArrayAsync(), work => Assert.Equal(DictionaryAiWorkStatus.Succeeded, work.Status));
            Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item => Assert.Null(item.LastReviewedAtUtc));
        }
        var repeat = await host.ResolveAsync(text);
        Assert.Equal(match.Lexeme.Id, Assert.Single(repeat.Matches).Lexeme.Id);
        Assert.Equal(calls, state.Generations.ToArray());
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresTheory]
    [InlineData("invalid_json")]
    [InlineData("uncertain")]
    [InlineData("correction")]
    [InlineData("http_503")]
    [InlineData("word_senses")]
    [InlineData("sense_translations")]
    [InlineData("dictionary_component_states")]
    public async Task Assessment_failure_preserves_HTTP_hit_and_atomic_content_without_false_freshness(string failure)
    {
        var database = await SeedAsync();
        var state = new ProviderState { BlockCoverage = true, Additions = true, Failure = failure };
        await using var host = await FlowHost.StartAsync(database, state, false, true, true);
        var original = await host.ResolveAsync("gehen");
        await state.CoverageEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        if (failure == "dictionary_component_states")
        {
            database.Fault.FailAfterUpdate = failure;
        }
        else if (failure is "word_senses" or "sense_translations")
        {
            database.Fault.FailAfterTable = failure;
        }
        state.CoverageRelease.TrySetResult();
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Failed);
        var repeat = await host.ResolveAsync("geht");
        Assert.Equal("resolved", repeat.Status);
        Assert.Equal(Assert.Single(original.Matches).Lexeme.Id, Assert.Single(repeat.Matches).Lexeme.Id);
        Assert.Equal(original.Matches[0].Lexeme.Senses[0].Id, repeat.Matches[0].Lexeme.Senses[0].Id);
        await using var db = database.Open();
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal(1, await db.SenseTranslations.CountAsync());
        Assert.Equal(0, await db.DictionarySources.CountAsync());
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item =>
        {
            Assert.Null(item.LastReviewedAtUtc);
            Assert.Null(item.NextReviewAtUtc);
            Assert.Null(item.ReviewedRevision);
        });
        var work = Assert.Single(await db.DictionaryAiWorkItems.ToArrayAsync());
        Assert.NotNull(work.LastFailureCode);
        Assert.Equal(failure == "http_503" ? 2 : 1, state.Generations.Count);
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresFact]
    public async Task Production_default_registrations_make_no_external_calls_or_dictionary_writes()
    {
        var database = await SeedAsync();
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state);
        Assert.Equal("resolved", (await host.ResolveAsync("geht")).Status);
        Assert.Equal("not_found", (await host.ResolveAsync("machen")).Status);
        Assert.False(host.App.Services.GetRequiredService<DictionaryAiRuntimePolicy>().Enabled);
        Assert.False(host.App.Services.GetRequiredService<DictionaryCoreCoveragePolicy>().Enabled);
        await using var db = database.Open();
        Assert.Equal(0, await db.DictionaryAiWorkItems.CountAsync());
        Assert.Equal(0, await db.DictionaryComponentStates.CountAsync());
        Assert.Equal(0, state.CountCalls);
        Assert.Empty(state.Generations);
        Assert.Equal(0, state.CredentialReads);
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresFact]
    public async Task GET_and_invalid_POST_requests_do_not_schedule_or_invoke_the_provider()
    {
        var database = await SeedAsync();
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, true, true, true);
        using var get = await host.Client.GetAsync("/api/dictionary/lookup?sourceLanguage=de&targetLanguage=en&text=geht");
        get.EnsureSuccessStatusCode();
        foreach (var payload in new[]
        {
            """{"text":"","queryLanguage":"de","learningLanguage":"de","referenceLanguage":"en"}""",
            """{"text":"gehen","queryLanguage":"fr","learningLanguage":"de","referenceLanguage":"en"}""",
            """{"text":"gehen","queryLanguage":"de","learningLanguage":"de","referenceLanguage":"de"}""",
            """{"text":"gehen","queryLanguage":"de","learningLanguage":"de","referenceLanguage":"en","extra":"forbidden"}"""
        })
        {
            using var response = await host.Client.PostAsync("/api/dictionary/resolve",
                new StringContent(payload, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid_input", (await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>())!.Status);
        }
        await using var db = database.Open();
        Assert.Equal(0, await db.DictionaryAiWorkItems.CountAsync());
        Assert.Empty(state.Generations);
        Assert.Equal(0, state.CredentialReads);
    }

    [VerbFlowPostgresTheory]
    [InlineData(DictionaryComponentReviewStatus.NeedsReview)]
    [InlineData(DictionaryComponentReviewStatus.Rejected)]
    public async Task Manually_blocked_core_still_returns_HTTP_data_without_assessment(DictionaryComponentReviewStatus review)
    {
        var database = await SeedAsync();
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            db.DictionaryComponentStates.Add(lexeme.AddComponentState(DictionaryComponentType.SenseInventory,
                DictionaryComponentCoverageStatus.Partial, review, "legacy-import-v1"));
            await db.SaveChangesAsync();
        }
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, true, true, true);
        Assert.Equal("resolved", (await host.ResolveAsync("gehen")).Status);
        await using var check = database.Open();
        Assert.Equal(0, await check.DictionaryAiWorkItems.CountAsync());
        Assert.Equal(review, (await check.DictionaryComponentStates.SingleAsync()).ReviewStatus);
        Assert.Empty(state.Generations);
    }

    [VerbFlowPostgresFact]
    public async Task HTTP_assessment_reuses_six_calendar_months_and_is_due_at_the_exact_boundary()
    {
        var database = await SeedAsync();
        database.Clock.UtcNow = new(2027, 8, 31, 12, 0, 0, DateTimeKind.Utc);
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, false, true, true);
        await host.ResolveAsync("gehen");
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded);
        var expiry = new DateTime(2028, 2, 29, 12, 0, 0, DateTimeKind.Utc);
        await using (var db = database.Open())
        {
            Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item => Assert.Equal(expiry, item.NextReviewAtUtc));
        }
        database.Clock.UtcNow = expiry.AddTicks(-10);
        await host.ResolveAsync("geht");
        Assert.Single(state.Generations);
        database.Clock.UtcNow = expiry;
        await host.ResolveAsync("go", "en");
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded, 2);
        Assert.Equal(2, state.Generations.Count);
        await using var check = database.Open();
        Assert.Equal(1, await check.WordSenses.CountAsync());
        Assert.Equal(1, await check.SenseTranslations.CountAsync());
    }

    [VerbFlowPostgresFact]
    public async Task Hosted_worker_restart_resumes_durable_pending_work_without_requeueing_the_search()
    {
        var database = await SeedAsync();
        var state = new ProviderState();
        await using (var first = await FlowHost.StartAsync(database, state, false, true, true))
        {
            await first.App.Services.GetServices<IHostedService>().OfType<DictionaryCoreCoverageWorker>().Single().StopAsync(default);
            Assert.Equal("resolved", (await first.ResolveAsync("gehen")).Status);
            await using var db = database.Open();
            Assert.Equal(DictionaryAiWorkStatus.Pending, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
            Assert.Empty(state.Generations);
        }
        await using (var restarted = await FlowHost.StartAsync(database, state, false, true, true))
        {
            await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded);
            Assert.Equal("resolved", (await restarted.ResolveAsync("geht")).Status);
            Assert.Single(state.Generations);
        }
    }

    [VerbFlowPostgresFact]
    public async Task Generated_core_returns_before_background_assessment_and_reuses_the_same_canonical_identity()
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        RoundClock(database);
        var state = new ProviderState { BlockCoverage = true, Additions = true };
        await using var host = await FlowHost.StartAsync(database, state, true, true, true);
        var first = await host.ResolveAsync("geht");
        Assert.Equal("resolved", first.Status);
        var original = Assert.Single(first.Matches);
        Assert.Single(original.Lexeme.Senses);
        await state.CoverageEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(state.CoverageRelease.Task.IsCompleted);
        state.CoverageRelease.TrySetResult();
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded, 4);
        var after = await host.ResolveAsync("go", "en");
        Assert.Equal(original.Lexeme.Id, Assert.Single(after.Matches).Lexeme.Id);
        Assert.Equal(2, after.Matches[0].Lexeme.Senses.Count);
        Assert.Equal(new[]
        {
            DictionaryAiQueryResolutionContract.SchemaVersion,
            DictionaryAiEnrichmentContract.SenseInventorySchemaVersion,
            DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion,
            DictionaryCoreCoverageContract.SchemaVersion
        }, state.Generations.ToArray());
        Assert.Equal(4, state.CountCalls);
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Core_claim_handles_EF_wrapped_serialization_conflicts_with_bounded_database_only_retries(bool exhausted)
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        RoundClock(database);
        database.Fault.SerializationFailuresRemaining = exhausted ? 13 : 1;
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, true, false, true);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve",
            new DictionaryResolutionRequest("gehen", "de", "de", "en"));
        var result = await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
        Assert.Equal(exhausted ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(exhausted ? "unavailable" : "resolved", result!.Status);
        Assert.Equal(0, database.Fault.SerializationFailuresRemaining);
        Assert.Equal(exhausted ? 0 : 3, state.Generations.Count);
        await using var db = database.Open();
        Assert.Equal(exhausted ? 0 : 1, await db.WordSenses.CountAsync());
        Assert.Equal(exhausted ? 0 : 1, await db.SenseTranslations.CountAsync());
        Assert.Equal(exhausted ? 0 : 3, await db.DictionaryAiWorkItems.CountAsync());
        await AssertNoPersonalOrOptionalWritesAsync(database);
    }

    [VerbFlowPostgresFact]
    public async Task Durable_assessment_enqueue_retries_wrapped_serialization_failure_before_provider_dispatch()
    {
        var database = await SeedAsync();
        database.Fault.SerializationFailuresRemaining = 1;
        var state = new ProviderState();
        await using var host = await FlowHost.StartAsync(database, state, false, true, true);
        Assert.Equal("resolved", (await host.ResolveAsync("gehen")).Status);
        await WaitForWorkAsync(database, DictionaryAiWorkStatus.Succeeded);
        Assert.Equal(0, database.Fault.SerializationFailuresRemaining);
        Assert.Single(state.Generations);
        await using var db = database.Open();
        Assert.Equal(1, await db.DictionaryAiWorkItems.CountAsync());
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal(1, await db.SenseTranslations.CountAsync());
    }

    private static async Task<DictionaryVerbFlowDatabase> SeedAsync()
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        await database.SeedAsync();
        RoundClock(database);
        await using var db = database.Open();
        var lexeme = await db.WordLexemes.SingleAsync();
        db.WordForms.Add(lexeme.AddForm("present_3s", "geht"));
        await db.SaveChangesAsync();
        return database;
    }

    private static void RoundClock(DictionaryVerbFlowDatabase database) =>
        database.Clock.UtcNow = new(database.Clock.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc);

    private static async Task WaitForWorkAsync(DictionaryVerbFlowDatabase database, DictionaryAiWorkStatus status, int count = 1)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            await using var db = database.Open();
            if (await db.DictionaryAiWorkItems.CountAsync(item => item.Status == status, timeout.Token) == count)
            {
                return;
            }
            await Task.Delay(25, timeout.Token);
        }
    }

    private static async Task AssertNoPersonalOrOptionalWritesAsync(DictionaryVerbFlowDatabase database)
    {
        await using var db = database.Open();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.UserLanguagePairs.CountAsync());
        Assert.Equal(0, await db.UserMeanings.CountAsync());
        Assert.Equal(0, await db.Collections.CountAsync());
        Assert.Equal(0, await db.CollectionItems.CountAsync());
        Assert.Equal(0, await db.ExampleSentences.CountAsync());
        Assert.Equal(0, await db.WordGrammarProfiles.CountAsync());
        Assert.Equal(0, await db.LexicalRelations.CountAsync());
        Assert.Equal(0, await db.Pronunciations.CountAsync());
    }

    private sealed class FlowHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        internal WebApplication App => app;
        internal HttpClient Client => client;

        internal static async Task<FlowHost> StartAsync(DictionaryVerbFlowDatabase database, ProviderState state,
            bool? generation = null, bool? assessment = null, bool? provider = null)
        {
            var root = Path.GetPathRoot(Path.GetTempPath())!;
            Assert.False(File.Exists(Path.Combine(root, ".env")));
            Assert.False(File.Exists(Path.Combine(root, "backend", ".env")));
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Testing", ContentRootPath = root,
                ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
            });
            builder.Configuration.Sources.Clear();
            await using (var db = database.Open())
            {
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:LexiLoopDb"] = db.Database.GetConnectionString()
                });
            }
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
            builder.Services.AddInfrastructure(builder.Configuration, root);
            builder.Services.RemoveAll<LexiLoopDbContext>();
            builder.Services.RemoveAll<DbContextOptions<LexiLoopDbContext>>();
            builder.Services.AddSingleton(database.Options);
            builder.Services.AddScoped(_ => database.Open());
            builder.Services.RemoveAll<IDateTimeProvider>();
            builder.Services.AddSingleton<IDateTimeProvider>(database.Clock);
            if (generation.HasValue)
            {
                builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryAiRuntimePolicy(generation.Value)));
            }
            if (assessment.HasValue)
            {
                builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryCoreCoveragePolicy(assessment.Value)));
            }
            builder.Services.RemoveAll<OpenAiDictionaryTransport>();
            builder.Services.AddSingleton(_ => new OpenAiDictionaryTransport(new HttpClient(new FakeHttpHandler(state)),
                () =>
                {
                    Interlocked.Increment(ref state.CredentialReads);
                    return "synthetic-test-credential";
                }));
            if (provider.HasValue)
            {
                builder.Services.RemoveAll<OpenAiDictionaryProvider>();
                builder.Services.AddScoped(services => new OpenAiDictionaryProvider(
                    services.GetRequiredService<OpenAiDictionaryTransport>(),
                    services.GetRequiredService<OpenAiDictionaryCallLimiter>(),
                    services.GetServices<IDictionaryAiWorkAuthorizer>(), provider.Value, new ProviderClock(database.Clock)));
            }
            builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
            var app = builder.Build();
            app.MapControllers();
            try
            {
                await app.StartAsync();
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        internal async Task<DictionaryResolutionResultDto> ResolveAsync(string text, string language = "de")
        {
            using var response = await client.PostAsJsonAsync("/api/dictionary/resolve", new DictionaryResolutionRequest(text, language, "de", "en"));
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>())!;
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await app.DisposeAsync();
        }
    }

    private sealed class ProviderClock(DictionaryVerbFlowDatabase.TestClock clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(clock.UtcNow);
    }

    private sealed class ProviderState
    {
        internal readonly ConcurrentQueue<string> Generations = new();
        internal readonly TaskCompletionSource CoverageEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource CoverageRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool BlockCoverage;
        internal bool Additions;
        internal string? Failure;
        internal int CountCalls;
        internal int CredentialReads;
    }

    private sealed class FakeHttpHandler(ProviderState state) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            Assert.Equal("api.openai.com", message.RequestUri!.Host);
            using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(token));
            if (message.RequestUri.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref state.CountCalls);
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            }
            Assert.False(body.RootElement.GetProperty("store").GetBoolean());
            Assert.Empty(body.RootElement.GetProperty("tools").EnumerateArray());
            var input = body.RootElement.GetProperty("input").GetString()!;
            using var context = JsonDocument.Parse(input);
            var schema = context.RootElement.GetProperty("schemaVersion").GetString()!;
            state.Generations.Enqueue(schema);
            object result;
            if (schema == DictionaryCoreCoverageContract.SchemaVersion)
            {
                state.CoverageEntered.TrySetResult();
                if (state.BlockCoverage)
                {
                    await state.CoverageRelease.Task.WaitAsync(token);
                }
                if (state.Failure == "http_503")
                {
                    return Reply("""{"error":{"code":"server_error"}}""", HttpStatusCode.ServiceUnavailable);
                }
                if (state.Failure == "invalid_json")
                {
                    return Envelope("{", body.RootElement.GetProperty("model").GetString()!);
                }
                var request = JsonSerializer.Deserialize<DictionaryCoreCoverageRequest>(input, Json)!;
                if (state.Failure == "uncertain")
                {
                    result = new DictionaryCoreCoverageResult(schema, request.Stage, "uncertain", null, [], "insufficient_confidence");
                }
                else
                {
                    result = new DictionaryCoreCoverageResult(schema, request.Stage, "completed",
                        new("assessed", request.ExistingData.Senses.Select(sense => sense.Reference).ToArray(),
                            state.Additions ? [new("new_sense", new("einen Ort verlassen", "de", null, null, null))] : [],
                            request.ExistingData.Senses.SelectMany(sense => sense.Translations).Select(item => item.Reference).ToArray(),
                            state.Additions ? [new("new_sense", "leave", "en", null, null, null)] : []),
                        state.Failure == "correction"
                            ? [new(request.ExistingData.Senses[0].Reference, "meaning_mismatch", "replacement must not persist", "de")] : [], null);
                }
            }
            else if (schema == DictionaryAiQueryResolutionContract.SchemaVersion)
            {
                var request = JsonSerializer.Deserialize<DictionaryAiQueryResolutionRequest>(input, Json)!;
                result = new DictionaryAiQueryResolutionResult(schema, request.Stage, "completed",
                    new("word", [new("gehen", "verb", "word", request.QueryText == "gehen" ? "headword" : "inflected_form", request.QueryText)]), [], null);
            }
            else if (schema == DictionaryAiEnrichmentContract.SenseInventorySchemaVersion)
            {
                var request = JsonSerializer.Deserialize<DictionaryAiSenseInventoryRequest>(input, Json)!;
                result = new DictionaryAiSenseInventoryResult(schema, request.Stage, "completed",
                    new(request.ExistingData.Senses.Select(sense => sense.Reference).ToArray(),
                        request.ExistingData.Senses.Count == 0 ? [new("sich bewegen", "de", null, null, null)] : []), [], null);
            }
            else if (schema == DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion)
            {
                var request = JsonSerializer.Deserialize<DictionaryAiTranslationCompletionRequest>(input, Json)!;
                result = new DictionaryAiTranslationCompletionResult(schema, request.Stage, "completed",
                    new(request.ExistingData.Senses.SelectMany(sense => sense.Translations).Select(item => item.Reference).ToArray(),
                        request.ExistingData.Senses.Where(sense => sense.Translations.Count == 0)
                            .Select(sense => new DictionaryAiNewTranslation(sense.Reference, "go", "en", null, null,
                                new("go", "verb", "word", [new("going", "present_participle")]))).ToArray()), [], null);
            }
            else
            {
                throw new InvalidOperationException("Search must not invoke optional enrichment.");
            }
            return Envelope(JsonSerializer.Serialize(result, result.GetType(), Json), body.RootElement.GetProperty("model").GetString()!);
        }

        private static HttpResponseMessage Envelope(string payload, string model) => Reply(JsonSerializer.Serialize(new
        {
            model, status = "completed", error = (string?)null, incomplete_details = (string?)null,
            output = new[] { new { type = "message", role = "assistant", status = "completed",
                content = new[] { new { type = "output_text", text = payload } } } },
            usage = new { input_tokens = 100, output_tokens = 10, output_tokens_details = new { reasoning_tokens = 0 } }
        }, Json));

        private static HttpResponseMessage Reply(string payload, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }
}
