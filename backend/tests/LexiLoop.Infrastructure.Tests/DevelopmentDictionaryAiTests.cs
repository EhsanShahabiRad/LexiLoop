using System.Reflection;
using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Infrastructure.Tests;

[Collection("Dictionary query dispatch")]
public sealed class DevelopmentDictionaryAiTests
{
    [Fact]
    public void NormalDevelopmentCompositionEnablesFreshHostsWithoutApprovalExpiryOrRunBudget()
    {
        Guid? allocation = null;
        for (var restart = 0; restart < 2; restart++)
        {
            var services = new ServiceCollection();
            services.AddSingleton(new DictionaryQueryRuntimePolicy());
            services.AddOpenAiDictionaryProvider(new ConfigurationBuilder().Build());
            services.AddDevelopmentDictionaryAi("Development", "http://localhost:5120;https://localhost:7049");
            using var provider = services.BuildServiceProvider();
            var policy = provider.GetRequiredService<DictionaryQueryRuntimePolicy>();
            Assert.True(policy.Enabled);
            Assert.False(policy.EnforceCostLimits);
            var runtime = provider.GetRequiredService<IDictionaryQueryAllocation>();
            Assert.True(runtime.IsActive);
            Assert.True(runtime.CanResumeAfterRestart);
            Assert.False(runtime.IsOperator);
            if (allocation.HasValue) Assert.Equal(allocation, runtime.AllocationId);
            allocation = runtime.AllocationId;
            Assert.Null(provider.GetService<OpenAiDictionaryRunBudget>());
            using var scope = provider.CreateScope();
            var adapter = scope.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>();
            Assert.True((bool)typeof(OpenAiDictionaryProvider).GetField("enabled", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(adapter)!);
            Assert.False((bool)typeof(OpenAiDictionaryProvider).GetField("enforceCostLimits", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(adapter)!);
        }
    }

    [Theory]
    [InlineData("http://0.0.0.0:5120")]
    [InlineData("http://localhost:5120;http://example.org")]
    [InlineData("")]
    public void DevelopmentActivationDoesNotCreatePublicBindings(string urls) =>
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddDevelopmentDictionaryAi("Development", urls));

    [Fact]
    public void DevelopmentChangeDoesNotActivateAnUnapprovedProductionHost()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new DictionaryQueryRuntimePolicy());
        services.AddDevelopmentDictionaryAi("Production", "https://example.org");
        using var provider = services.BuildServiceProvider();
        Assert.False(provider.GetRequiredService<DictionaryQueryRuntimePolicy>().Enabled);
        Assert.Null(provider.GetService<DevelopmentDictionaryAi>());
    }

    [Fact]
    public void RemovedMonetaryCeilingDoesNotRemoveTokenCeilingsOrUsageAccounting()
    {
        var type = typeof(OpenAiDictionaryProvider).Assembly.GetType("LexiLoop.Infrastructure.Dictionary.Ai.OpenAiDictionaryBudget")!;
        object Budget(bool enforce) => Activator.CreateInstance(type, new object[] { enforce })!;
        var reserve = type.GetMethod("Reserve", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var uncapped = Budget(false);
        for (var i = 0; i < 60; i++) Assert.NotNull(reserve.Invoke(uncapped, ["owner_" + i, 100, 4096, "gpt-6-luna"]));
        var capped = Budget(true);
        var failure = Assert.Throws<TargetInvocationException>(() =>
        {
            for (var i = 0; i < 60; i++) reserve.Invoke(capped, ["owner_" + i, 100, 4096, "gpt-6-luna"]);
        });
        Assert.Equal("job_cost_limit", Assert.IsType<DictionaryAiProviderException>(failure.InnerException).ReasonCode);
        var tokenBound = Budget(false);
        for (var i = 0; i < 3; i++) reserve.Invoke(tokenBound, ["owner", 16384, 100, "gpt-6-luna"]);
        var tokenFailure = Assert.Throws<TargetInvocationException>(() => reserve.Invoke(tokenBound, ["owner", 16384, 100, "gpt-6-luna"]));
        Assert.Equal("chain_budget_limit", Assert.IsType<DictionaryAiProviderException>(tokenFailure.InnerException).ReasonCode);
    }

    [OriginalReviewTemporaryFact]
    public async Task RestartClosesInterruptedIntentAndRetainsSettledAttemptsWithoutCanonicalWrites()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db = fixture.Open();
        var runtime = new DevelopmentDictionaryAi();
        var (root, job) = await SeedAsync(db, runtime);
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount, 1,
            null, null, 0, 0, "gpt-6-luna", "fixture", DateTime.UtcNow);
        count.Dispatch(DateTime.UtcNow); count.SettleCount(100, DateTime.UtcNow);
        var generation = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.Generation, 1,
            count.Id, 100, 4096, .01m, "gpt-6-luna", "fixture", DateTime.UtcNow);
        generation.Dispatch(DateTime.UtcNow); generation.SettleGeneration(100, 10, 0, .000015m, DateTime.UtcNow);
        db.DictionaryQueryAttempts.AddRange(count, generation); await db.SaveChangesAsync();
        await Recover(db, runtime);
        Assert.True(runtime.IsActive);
        Assert.Equal(DictionaryQueryExecutionState.Closed, root.ExecutionState);
        Assert.Equal("cancelled", root.LastFailureCode);
        Assert.Equal(DictionaryQueryJobState.Cancelled, job.State);
        Assert.Equal(DictionaryQueryAttemptState.Settled, generation.State);
        Assert.Equal(.000015m, generation.ActualUsd);
        Assert.Empty(await db.Words.ToArrayAsync());
        var restarted = new DevelopmentDictionaryAi(); await Recover(db, restarted);
        Assert.True(restarted.IsActive);
        Assert.Equal(2, await db.DictionaryQueryAttempts.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task CrashDuringCountIsRecordedAsUnknownAndCannotBeClearedByRestart()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db = fixture.Open(); var runtime = new DevelopmentDictionaryAi();
        var (root, job) = await SeedAsync(db, runtime);
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount, 1,
            null, null, 0, 0, "gpt-6-luna", "fixture", DateTime.UtcNow);
        count.Dispatch(DateTime.UtcNow); db.DictionaryQueryAttempts.Add(count); await db.SaveChangesAsync();
        await Recover(db, runtime);
        Assert.False(runtime.IsActive);
        Assert.Equal(DictionaryQueryAttemptState.Unknown, count.State);
        Assert.Equal(DictionaryQueryExecutionState.Suspended, root.ExecutionState);
        var restarted = new DevelopmentDictionaryAi(); await Recover(db, restarted);
        Assert.False(restarted.IsActive);
        Assert.Empty(await db.Words.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task UncappedDevelopmentRestartRetainsUnknownCostAndStopsOnlyItsOperation()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db = fixture.Open(); var runtime = new DevelopmentDictionaryAi();
        var (root, job) = await SeedAsync(db, runtime);
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount, 1,
            null, null, 0, 0, "gpt-6.2-sol", "fixture", DateTime.UtcNow);
        count.Dispatch(DateTime.UtcNow); count.SettleCount(2707, DateTime.UtcNow);
        var generation = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.Generation, 1,
            count.Id, 2707, 4096, .054495m, "gpt-6.2-sol", "fixture", DateTime.UtcNow);
        generation.Dispatch(DateTime.UtcNow);
        db.AddRange(count, generation); await db.SaveChangesAsync();
        await Recover(db, runtime);
        Assert.False(runtime.IsActive);
        var originalClosedAt = root.ClosedAtUtc;
        runtime = new DevelopmentDictionaryAi();
        await Recover(db, runtime, new(true, false));
        Assert.True(runtime.IsActive);
        Assert.Equal(DictionaryQueryAttemptState.Unknown, generation.State);
        Assert.Null(generation.ActualUsd);
        Assert.Equal(.054495m, generation.ReservedUsd);
        Assert.Equal(DictionaryQueryExecutionState.Closed, root.ExecutionState);
        Assert.Equal(originalClosedAt, root.ClosedAtUtc);
        var restarted = new DevelopmentDictionaryAi(); await Recover(db, restarted, new(true, false));
        Assert.True(restarted.IsActive);
        Assert.Equal(2, await db.DictionaryQueryAttempts.CountAsync());
        Assert.Empty(await db.Words.ToArrayAsync());
        var now = DateTime.UtcNow;
        db.DictionaryQueryOperations.Add(new("fixtureverb", root.QueryLanguageId, root.LearningLanguageId,
            root.ReferenceLanguageId, restarted.AllocationId, "{}", now, now));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.DictionaryQueryOperations.CountAsync());
        var capped = new DevelopmentDictionaryAi(); await Recover(db, capped, new(true));
        Assert.False(capped.IsActive);
    }

    [OriginalReviewTemporaryFact]
    public async Task NeverDispatchedAttemptIsCancelledWithoutInventingSpend()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db = fixture.Open(); var runtime = new DevelopmentDictionaryAi();
        var (root, job) = await SeedAsync(db, runtime);
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount, 1,
            null, null, 0, 0, "gpt-6-luna", "fixture", DateTime.UtcNow);
        db.DictionaryQueryAttempts.Add(count); await db.SaveChangesAsync();
        await Recover(db, runtime);
        Assert.True(runtime.IsActive);
        Assert.Equal(DictionaryQueryAttemptState.Cancelled, count.State);
        Assert.Null(count.ActualUsd);
    }

    [OriginalReviewTemporaryFact]
    public async Task DatabaseMoneyCeilingIsOptionalWhileSettledUsageRemainsDurable()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db = fixture.Open(); var runtime = new DevelopmentDictionaryAi();
        var (root, job) = await SeedAsync(db, runtime);
        db.Entry(job).Property(j => j.ContextJson).CurrentValue = JsonSerializer.Serialize(new
        {
            schemaVersion = "lexiloop-query-job-context-v3",
            binding = new { learningLanguageId = root.LearningLanguageId, referenceLanguageId = root.ReferenceLanguageId,
                expectedLexicalIdentity = (object?)null, wordLexemeId = (Guid?)null, candidateId = (Guid?)null },
            request = new { schemaVersion = job.SchemaVersion, stage = "query_resolution", learningLanguage = "de",
                referenceLanguage = "en", completenessProfileVersion = root.ProfileVersion }
        });
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount, 1,
            null, null, 0, 0, "gpt-6-luna", "fixture", DateTime.UtcNow);
        count.Dispatch(DateTime.UtcNow); count.SettleCount(100, DateTime.UtcNow);
        // A retained accounting fixture deliberately exceeds the old USD0.10 admission ceiling.
        var generation = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.Generation, 1,
            count.Id, 100, 4096, .11m, "gpt-6-luna", "fixture", DateTime.UtcNow);
        generation.Dispatch(DateTime.UtcNow); generation.SettleGeneration(100, 10, 0, .11m, DateTime.UtcNow);
        db.DictionaryQueryAttempts.AddRange(count, generation); await db.SaveChangesAsync();
        var method = typeof(EfDictionaryAiRuntimeStore).GetMethod("CheckQueryBudgetAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var uncapped = new EfDictionaryAiRuntimeStore(fixture.Options, new LexiLoop.Infrastructure.Services.SystemDateTimeProvider(),
            queryPolicy: new(true, false), queryAllocation: runtime);
        await (Task)method.Invoke(uncapped, [db, root, job, .001m, 100, 4096, CancellationToken.None])!;
        var capped = new EfDictionaryAiRuntimeStore(fixture.Options, new LexiLoop.Infrastructure.Services.SystemDateTimeProvider(),
            queryPolicy: new(true), queryAllocation: runtime);
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(async () =>
            await (Task)method.Invoke(capped, [db, root, job, .001m, 100, 4096, CancellationToken.None])!);
        Assert.Equal("job_cost_limit", failure.ReasonCode);
        Assert.Equal(.11m, await db.DictionaryQueryAttempts.Where(a => a.Id == generation.Id).Select(a => a.ActualUsd).SingleAsync());
    }

    private static async Task<(DictionaryQueryOperation, DictionaryQueryJob)> SeedAsync(
        LexiLoop.Infrastructure.Persistence.LexiLoopDbContext db, DevelopmentDictionaryAi allocation)
    {
        var de = await db.Languages.Where(l => l.Code == "de").Select(l => l.Id).SingleAsync();
        var en = await db.Languages.Where(l => l.Code == "en").Select(l => l.Id).SingleAsync();
        var now = DateTime.UtcNow;
        var root = new DictionaryQueryOperation("fixtureverb", de, de, en, allocation.AllocationId, "{}", now, now);
        var page = new DictionaryQueryPage(root.Id, 1, now);
        var job = new DictionaryQueryJob(root.Id, DictionaryQueryJobPurpose.Discovery, DictionaryAiStage.QueryResolution,
            DictionaryLazyContract.ResolutionSchema, page.Id, null, null, now);
        db.AddRange(root, page, job); await db.SaveChangesAsync(); return (root, job);
    }

    private static async Task Recover(LexiLoop.Infrastructure.Persistence.LexiLoopDbContext db, DevelopmentDictionaryAi allocation,
        DictionaryQueryRuntimePolicy? policy = null)
    {
        await using var gate = new DictionaryQueryDispatchGate(policy: policy);
        await (Task)typeof(DictionaryQueryDispatchGate).GetMethod("RecoverRuntimeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(gate, [db, allocation, CancellationToken.None])!;
    }
}
