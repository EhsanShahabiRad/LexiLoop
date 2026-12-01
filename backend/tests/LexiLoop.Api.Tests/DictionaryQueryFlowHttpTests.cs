using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryQueryFlowHttpTests
{
    [Fact]
    public async Task CurrentPostWaitsOnlyForFirstCommittedMatchAndKeepsThePublicEnvelope()
    {
        var engine = new Engine();
        await using var host = await Host.StartAsync(engine, true);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", new DictionaryResolutionRequest("gehen", "de", "de", "en"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("resolved", body.RootElement.GetProperty("status").GetString());
        Assert.Single(body.RootElement.GetProperty("matches").EnumerateArray());
        Assert.Equal(6, body.RootElement.EnumerateObject().Count());
        Assert.False(body.RootElement.TryGetProperty("operationId", out _));
        Assert.False(body.RootElement.TryGetProperty("progress", out _));
        Assert.Equal(1, engine.Starts);
        Assert.Equal(1, engine.Commits);
    }

    [Fact]
    public async Task GetRemainsReadOnlyEvenWhenTheNewWorkerIsEnabled()
    {
        var engine = new Engine();
        await using var host = await Host.StartAsync(engine, true);
        using var response = await host.Client.GetAsync("/api/dictionary/lookup?sourceLanguage=de&targetLanguage=en&text=gehen");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, engine.Starts);
        Assert.Equal(0, engine.Commits);
        Assert.Equal(0, engine.Reads);
    }

    [Fact]
    public async Task AnUnavailableOperationWithoutMatchesRetainsHttp503()
    {
        var engine = new Engine();
        await using var host = await Host.StartAsync(engine, false);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", new DictionaryResolutionRequest("gehen", "de", "de", "en"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
        Assert.Equal("unavailable", body!.Status);
        Assert.Empty(body.Matches);
    }

    [Fact]
    public async Task AUsableHitDoesNotWaitForAWorkerOrExposePrivateProgress()
    {
        var engine = new Engine { Available = true };
        await using var host = await Host.StartAsync(engine, false);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", new DictionaryResolutionRequest("gehen", "de", "de", "en"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, engine.Reads);
        Assert.Equal(0, engine.Commits);
    }

    [Fact]
    public async Task UnknownPublicRequestFieldsStayInvalidWithoutStartingWork()
    {
        var engine = new Engine();
        await using var host = await Host.StartAsync(engine, false);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve",
            new { text = "gehen", queryLanguage = "de", learningLanguage = "de", referenceLanguage = "en", allocationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, engine.Starts);
    }

    private sealed class Host(WebApplication application, HttpClient client) : IAsyncDisposable
    {
        internal HttpClient Client => client;
        internal static async Task<Host> StartAsync(Engine engine, bool worker)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Testing", ContentRootPath = Path.GetTempPath(),
                ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
            });
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();
            engine.WaitForWorker = worker;
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
            builder.Services.AddSingleton<IDateTimeProvider, Clock>();
            builder.Services.AddSingleton(new DictionaryResolutionPolicy(256, "de-verb-v1"));
            builder.Services.AddSingleton(new DictionaryCoreCoveragePolicy());
            builder.Services.AddSingleton(new DictionaryQueryRuntimePolicy(true));
            builder.Services.AddSingleton<IDictionaryQueryOperations>(engine);
            builder.Services.AddSingleton<IDictionaryQueryProcessor>(engine);
            builder.Services.AddSingleton<IDictionaryResolutionStore, Canonical>();
            builder.Services.AddScoped<IDictionaryResolutionService, DictionaryResolutionService>();
            builder.Services.AddSingleton<IDictionaryLookupService, Lookup>();
            if (worker) builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
            var application = builder.Build();
            application.MapControllers();
            await application.StartAsync();
            var address = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new(application, new HttpClient { BaseAddress = new(address), Timeout = TimeSpan.FromSeconds(10) });
        }
        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await application.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await application.DisposeAsync();
        }
    }

    private sealed class Clock : IDateTimeProvider { public DateTime UtcNow => DateTime.UtcNow; }
    private sealed class Canonical : IDictionaryResolutionStore
    {
        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(DictionaryResolutionQuery query, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyList<DictionaryResolutionMatchDto>>([]);
    }
    private sealed class Lookup : IDictionaryLookupService
    {
        public Task<DictionaryLookupResultDto> LookupAsync(DictionaryLookupRequest request, CancellationToken token = default) =>
            Task.FromResult(new DictionaryLookupResultDto(request.Text, request.SourceLanguage, request.TargetLanguage, true, false, []));
    }

    private sealed class Engine : IDictionaryQueryOperations, IDictionaryQueryProcessor
    {
        public bool Enabled => true;
        internal volatile bool Available;
        internal bool WaitForWorker;
        private int published;
        internal int Starts;
        internal int Reads;
        internal int Commits;
        private readonly Guid operationId = Guid.NewGuid();

        private IReadOnlyList<DictionaryResolutionMatchDto> Matches() => Available ?
            [new("headword", "gehen", [], new(Guid.NewGuid(), "gehen", "gehen", "de"),
                new(Guid.NewGuid(), Guid.NewGuid(), "verb", "Verb", "word", null, 0,
                    [new(Guid.NewGuid(), "sich bewegen", null, null, null, 0,
                        [new(Guid.NewGuid(), "en", "go", "go", null, null, 0, false)], [])],
                    [], [], [], [], [], []))] : [];

        public Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request, DateTime requestedAtUtc, CancellationToken token)
        {
            Interlocked.Increment(ref Starts);
            return Task.FromResult(new DictionaryQueryStartResult("lexiloop-query-operation-v3",
                "admitted", operationId, Matches(), null, null));
        }

        public Task<DictionaryQueryReadResult> ReadAsync(Guid id, DictionaryQueryResultCursor? cursor, CancellationToken token)
        {
            Interlocked.Increment(ref Reads);
            return Task.FromResult(new DictionaryQueryReadResult(Available || WaitForWorker ? "page_ready" : "unavailable",
                null, Matches(), null, null, Available ? null : "provider_unavailable"));
        }

        public async Task<bool> ProcessNextAsync(CancellationToken token)
        {
            if (Volatile.Read(ref Starts) == 0 || Available) return false;
            if (Interlocked.CompareExchange(ref published, 1, 0) != 0) return false;
            await Task.Delay(25, token);
            Available = true;
            Interlocked.Increment(ref Commits);
            return true;
        }
        public Task RequestOptionalAsync(Guid id, IReadOnlyList<string> stages, CancellationToken token) =>
            throw new InvalidOperationException("POST must not schedule optional stages.");
        public Task CancelAsync(Guid id, CancellationToken token) =>
            throw new InvalidOperationException("Caller cancellation must not cancel shared work.");
    }
}
