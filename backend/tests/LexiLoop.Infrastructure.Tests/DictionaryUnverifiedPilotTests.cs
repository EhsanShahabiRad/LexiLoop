using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Evaluation;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LexiLoop.Infrastructure.Tests;

[Collection("Query evaluation PostgreSQL")]
public sealed class DictionaryUnverifiedPilotTests
{
    [Theory]
    [InlineData("acknowledgement")]
    [InlineData("expired")]
    [InlineData("infinite")]
    [InlineData("utc")]
    [InlineData("budget")]
    [InlineData("operator")]
    [InlineData("pricing")]
    public void PilotRequiresExplicitFiniteApprovalAndUnchangedMoneyControls(string failure)
    {
        var now = DateTime.UtcNow;
        var approval = Approval(now);
        approval = failure switch
        {
            "acknowledgement" => approval with { UnverifiedQualityAcknowledged = false },
            "expired" => approval with { ExpiresAtUtc = now },
            "infinite" => approval with { ExpiresAtUtc = now.AddSeconds(4801) },
            "utc" => approval with { ExpiresAtUtc = DateTime.SpecifyKind(approval.ExpiresAtUtc, DateTimeKind.Unspecified) },
            "budget" => approval with { Policy = approval.Policy with
                { Budget = approval.Policy.Budget with { MaximumEur = 5.01m } } },
            "operator" => approval with { Policy = approval.Policy with
                { Budget = approval.Policy.Budget with { OperatorControlsConfirmed = false } } },
            _ => approval with { Policy = approval.Policy with { InputUsdPerMillionTokens = 1m } }
        };
        Assert.Throws<InvalidOperationException>(() => approval.Validate(now));
    }

    [Fact]
    public void PilotHoldsOneConservativeGrantWithoutPassingAnyEvaluation()
    {
        var now = DateTime.UtcNow;
        var approval = Approval(now);
        using var journal = DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(PathName(), approval, now);
        Assert.False(journal.Current.AllPassed);
        Assert.Equal(0, journal.Current.CompletedRepetitions);
        Assert.Equal(DictionaryUnverifiedPilotApproval.Mode, journal.Current.BaselineId);
        Assert.Throws<InvalidOperationException>(() => journal.BeginActivation());
        Assert.Throws<InvalidOperationException>(() => journal.BeginRepetition(1));
        var budget = journal.BeginUnverifiedPilot();
        Assert.Equal(3.5m, budget.MaximumUsd);
        Assert.Equal(budget.MaximumUsd, journal.Current.ActiveMaximumUsd);
        Assert.Throws<InvalidOperationException>(() => journal.BeginUnverifiedPilot());
        Assert.Throws<InvalidOperationException>(() => journal.CompleteRepetition(budget.Current, true));
        Assert.False(journal.Current.AllPassed);
        Assert.Equal(0, journal.Current.CompletedRepetitions);
    }

    [Fact]
    public void PilotRejectsConcurrentWritersAndRestartWithoutReissuingCredit()
    {
        var now = DateTime.UtcNow;
        var approval = Approval(now);
        var path = PathName();
        using (var journal = DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(path, approval, now))
        {
            journal.BeginUnverifiedPilot();
            Assert.Throws<IOException>(() =>
                DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(path, approval, now));
        }
        Assert.Throws<InvalidOperationException>(() =>
            DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(path, approval, now));
        var state = JsonSerializer.Deserialize<DictionaryEvaluationApprovalState>(File.ReadLines(path).Last())!;
        Assert.True(state.Stopped);
        Assert.False(state.AllPassed);
        Assert.Equal(3.5m, state.ActiveMaximumUsd);
    }

    [Fact]
    public void PilotCannotConsumeAnExistingEvaluationApprovalOrReleaseUnknownBilling()
    {
        var now = DateTime.UtcNow;
        var approval = Approval(now);
        var path = PathName();
        var reference = JsonSerializer.Serialize(SyntheticEvaluationReference.Create(), DictionaryEvaluationReferences.Json);
        using (var evaluation = new DictionaryEvaluationApprovalJournal(path, approval.Policy.Budget, reference, now))
            Assert.Throws<InvalidOperationException>(() => evaluation.BeginUnverifiedPilot());
        Assert.Throws<InvalidOperationException>(() =>
            DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(path, approval, now));
        var pilotPath = PathName();
        using (var journal = DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(pilotPath, approval, now))
        {
            var budget = journal.BeginUnverifiedPilot();
            budget.Abandon(budget.Reserve(100, 100));
            Assert.True(budget.Current.IsStopped);
            Assert.Equal(1, budget.Current.UnknownReservations);
            Assert.Equal(3.5m, journal.Current.ActiveMaximumUsd);
            journal.Stop();
        }
        Assert.Throws<InvalidOperationException>(() =>
            DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(pilotPath, approval, now));
        Assert.Throws<InvalidOperationException>(() =>
            new DictionaryEvaluationApprovalJournal(pilotPath, approval.Policy.Budget, reference, now));
    }

    [DictionaryPostgresFact]
    public async Task EmptyPilotUsesExistingControllersDisclosesUnverifiedQualityAndStopsAtExpiry()
    {
        var target = await DictionaryEvaluationDatabase.CreateAsync();
        await target.PrepareUnverifiedPilotAsync();
        var state = await target.DescribeAsync("pilot", "empty", default);
        Assert.Equal(28, state.Tables);
        Assert.Equal(0, state.Lexemes);
        Assert.Equal(0, state.Senses);
        Assert.Equal(0, state.Translations);
        Assert.Equal(0, await target.PersonalRowsAsync(default));
        var clock = new Clock();
        var approval = Approval(DateTime.UtcNow) with { ExpiresAtUtc = DateTime.UtcNow.AddSeconds(8) };
        var budget = new OpenAiDictionaryRunBudget(0.1m);
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new NoCalls()), () => "synthetic-pilot-only");
        await using var app = EvaluationCommand.BuildQueryApplication(target, budget, new(clock),
            fakeTransport: transport, timeProvider: clock, unverifiedPilot: approval);
        await using (var scope = app.Services.CreateAsyncScope())
            await app.Services.GetRequiredService<DictionaryQueryDispatchGate>().InitializeAsync(
                scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
                app.Services.GetRequiredService<IDictionaryQueryAllocation>(), app.Services.GetRequiredService<OpenAiDictionaryCallLimiter>(), default);
        clock.Now = clock.Now.AddSeconds(61);
        await app.StartAsync();
        var shutdown = app.WaitForShutdownAsync();
        using var client = new HttpClient
        {
            BaseAddress = new(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())
        };
        try
        {
            using var response = await client.GetAsync("/health");
            var health = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("unverified", health.GetProperty("qualityStatus").GetString());
            Assert.False(health.GetProperty("evaluationsPassed").GetBoolean());
            Assert.True(health.GetProperty("aiEnabled").GetBoolean());
            Assert.Equal("unverified", Assert.Single(response.Headers.GetValues("X-LexiLoop-Quality")));
            using var invalid = await client.PostAsJsonAsync("/api/dictionary/resolve",
                new { text = "", queryLanguage = "de", learningLanguage = "de", referenceLanguage = "en" });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            await shutdown.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(budget.Current.IsStopped);
            Assert.Equal(0, budget.Current.SettledUsd);
            await using var db = new LexiLoopDbContext(target.Options);
            Assert.Empty(await db.DictionaryQueryAttempts.ToArrayAsync());
        }
        finally { await app.StopAsync(); }
    }

    private static DictionaryUnverifiedPilotApproval Approval(DateTime now) => new(
        new(new(Guid.NewGuid(), 5m, 3, DateOnly.FromDateTime(now), 1m,
                "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml", true),
            OpenAiDictionaryPolicy.Model, "default", "none", 0.10m, 0.50m, now,
            "https://developers.openai.com/api/docs/models/gpt-6-luna"),
        now.AddSeconds(4800), true);

    private static string PathName() =>
        Path.Combine(Path.GetTempPath(), "lexiloop-unverified-pilot-tests", Guid.NewGuid() + ".jsonl");

    private sealed class Clock : TimeProvider, IDateTimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public DateTime UtcNow => Now.UtcDateTime;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class NoCalls : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            throw new InvalidOperationException("No outbound calls are expected in this pilot health/expiry test.");
    }
}

