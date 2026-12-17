using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Research.Evaluation;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using LexiLoop.Infrastructure.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Research.Tests;

public sealed class OpenAiDictionaryBillingResearchTests
{
    [DictionaryPostgresFact]
    public async Task RejectedPayloadSettlesTheActualDatabaseJournalWithoutPartialCanonicalRows()
    {
        var target = await DictionaryEvaluationDatabase.CreateAsync();
        await target.PrepareUnverifiedPilotAsync();
        var clock = new DatabaseClock();
        var envelope = Envelope("{}", 983, 138);
        envelope["output"]![0]!["content"]![0]!["type"] = "refusal";
        using var transport = Transport(envelope);
        var budget = new OpenAiDictionaryRunBudget(1m);
        await using var app = EvaluationCommand.BuildQueryApplication(target, budget, new(clock),
            fakeTransport: transport, timeProvider: clock);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await app.Services.GetRequiredService<DictionaryQueryDispatchGate>().InitializeAsync(
                scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
                app.Services.GetRequiredService<IDictionaryQueryAllocation>(), app.Services.GetRequiredService<OpenAiDictionaryCallLimiter>(), default);
            await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionStore>().FindAsync(
                new("gehen", "de", "de", "en", "de-verb-v1", clock.UtcNow), default);
            await scope.ServiceProvider.GetRequiredService<IDictionaryAiIdentityRuntimeStore>()
                .DiscoverIdentityAsync(new("gehen", "de", "de", "en"), default);
        }
        clock.Now = clock.Now.AddSeconds(61);
        await app.StartAsync();
        using var client = new HttpClient
        {
            BaseAddress = new(app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.Single()),
            Timeout = TimeSpan.FromSeconds(75)
        };
        try
        {
            using var response = await client.PostAsJsonAsync("/api/dictionary/resolve",
                new DictionaryResolutionRequest("gehen", "de", "de", "en"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            await using var db = new LexiLoopDbContext(target.Options);
            var attempts = await db.DictionaryQueryAttempts.ToArrayAsync();
            Assert.Equal(2, attempts.Length);
            Assert.All(attempts, item => Assert.Equal(DictionaryQueryAttemptState.Settled, item.State));
            var generated = Assert.Single(attempts, item => item.RequestKind == DictionaryQueryRequestKind.Generation);
            Assert.Equal(0.0001673m, generated.ActualUsd);
            Assert.Equal(983, generated.ActualInputTokens);
            Assert.Equal(138, generated.ActualOutputTokens);
            Assert.Equal("provider_unavailable", (await db.DictionaryQueryOperations.SingleAsync()).LastFailureCode);
            Assert.Empty(await db.WordLexemes.ToArrayAsync());
            Assert.Equal(0, await target.PersonalRowsAsync(default));
            Assert.Equal(0, budget.Current.UnknownReservations);
            Assert.Equal(0.0001673m, budget.Current.SettledUsd);
            Assert.False(budget.Current.IsStopped);
        }
        finally { await app.StopAsync(); }
    }

    private sealed class DatabaseClock : TimeProvider, IDateTimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public DateTime UtcNow => Now.UtcDateTime;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static OpenAiDictionaryTransport Transport(JsonObject envelope) => new(
        new HttpClient(new Handler(request => Task.FromResult(
            request.RequestUri!.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal)
                ? Reply("""{"object":"response.input_tokens","input_tokens":983}""")
                : Reply(envelope.ToJsonString())))),
        () => "synthetic-billing-settlement-test");

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var call = new CapturedRequest(request.RequestUri!.AbsoluteUri,
                await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
            return await MatchRequestedModelAsync(await reply(request), call, token);
        }
    }

}
