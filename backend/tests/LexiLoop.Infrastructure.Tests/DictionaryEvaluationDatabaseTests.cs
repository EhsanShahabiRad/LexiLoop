using LexiLoop.Application.Dictionary;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Evaluation;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryEvaluationDatabaseTests
{
    [DictionaryPostgresFact]
    public async Task SnapshotsUseOnlyTheApprovedClusterAndReproduceColdAndPreloadedContents()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var cold = await database.CreateSnapshotAsync(reference, test, "cold", DateTime.UtcNow);
        var full = await database.CreateSnapshotAsync(reference, test, "preloaded_usable", DateTime.UtcNow);
        var partial = await database.CreateSnapshotAsync(reference, test, "preloaded_missing_common_sense", DateTime.UtcNow);
        Assert.StartsWith("lexiloop_eval_", database.DatabaseName);
        Assert.Equal(22, (await cold.DescribeAsync(test.Id, "cold", default)).Tables);
        Assert.Equal(0, (await cold.DescribeAsync(test.Id, "cold", default)).Lexemes);
        Assert.Equal(2, (await full.DescribeAsync(test.Id, "preloaded_usable", default)).Senses);
        Assert.Equal(1, (await partial.DescribeAsync(test.Id, "preloaded_missing_common_sense", default)).Senses);
        Assert.Equal(0, await full.PersonalRowsAsync(default));
        await using var db = new LexiLoopDbContext(full.Options);
        var store = new EfDictionaryLookupService(db, new FakeCurrentUserService());
        var matches = await store.FindAsync(new("gehen", "de", "de", "en", "de-verb-v1", DateTime.UtcNow));
        var response = new DictionaryResolutionResultDto("gehen", "de", "de", "en", "found", matches);
        var actual = await DictionaryEvaluationProjection.ReadAsync(db, response);
        var scored = SyntheticEvaluationReference.Score(reference, test, "preloaded_usable", actual);
        Assert.True(scored.Usable);
        Assert.All(scored.Metrics.Values, item => Assert.Equal(100m, item.PrecisionPercent));
    }

    [DictionaryPostgresFact]
    public async Task ExistingUsableHomographCannotClaimTheMissingSiblingWasResolved()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D23");
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var target = await database.CreateSnapshotAsync(reference, test, "preloaded_mixed_homograph", DateTime.UtcNow);
        var budget = new OpenAiDictionaryRunBudget(1);
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new RejectingHandler()), () => "synthetic-test-credential");
        using var services = EvaluationCommand.BuildServices(target, budget, new(), transport);
        using var scope = services.CreateScope();
        var response = await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionService>().ResolveAsync(test.Request);
        var provider = scope.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>();
        Assert.Single(response.Matches);
        Assert.Empty(provider.Usage);
        await using var db = new LexiLoopDbContext(target.Options);
        var actual = await DictionaryEvaluationProjection.ReadAsync(db, response);
        var score = SyntheticEvaluationReference.Score(reference, test, "preloaded_mixed_homograph", actual);
        Assert.Equal(2, score.Metrics["candidate_set"].RequiredFacts);
        Assert.Equal(1, score.Metrics["candidate_set"].MatchedRequiredFacts);
        Assert.Equal(50m, score.Metrics["candidate_set"].CoveragePercent);
        Assert.False(score.Usable);
        Assert.Equal(0, budget.Current.AccountedUsd);
        Assert.Equal(0, await target.PersonalRowsAsync(default));
    }

    [DictionaryPostgresFact]
    public async Task PreloadedReflexiveQueryMustNotBeMistakenForAMatchingAtomicForm()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D19");
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var target = await database.CreateSnapshotAsync(reference, test, "preloaded_usable", DateTime.UtcNow);
        await using var db = new LexiLoopDbContext(target.Options);
        var store = new EfDictionaryLookupService(db, new FakeCurrentUserService());
        var matches = await store.FindAsync(new("sich erinnern", "de", "de", "en", "de-verb-v1", DateTime.UtcNow));
        Assert.Empty(matches);
        Assert.Equal(0, await target.PersonalRowsAsync(default));
    }

    private sealed class RejectingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            throw new InvalidOperationException("Unexpected fake-provider dispatch in a canonical-hit test.");
    }
}

