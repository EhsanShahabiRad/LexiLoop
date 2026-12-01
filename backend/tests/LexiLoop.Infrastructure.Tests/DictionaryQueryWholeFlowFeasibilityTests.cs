using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryWholeFlowFeasibilityTests
{
    [Fact]
    public void CheckedTakeInventoryIsOnlyALowerBoundAndFitsCurrentCapacity()
    {
        var evidence = Read();
        Assert.Equal("lexiloop-de-verb-take-whole-flow-lower-bound-v1",
            evidence["artifactVersion"]!.GetValue<string>());
        Assert.True(evidence["lowerBoundOnly"]!.GetValue<bool>());
        Assert.False(evidence["eligibleForEvaluation"]!.GetValue<bool>());
        Assert.False(evidence["humanVerified"]!.GetValue<bool>());
        Assert.False(evidence["providerOutputUsedAsReference"]!.GetValue<bool>());
        Assert.Equal("take", evidence["request"]!["text"]!.GetValue<string>());
        Assert.Equal("en", evidence["request"]!["queryLanguage"]!.GetValue<string>());
        Assert.Equal("de", evidence["request"]!["learningLanguage"]!.GetValue<string>());
        Assert.Equal("en", evidence["request"]!["referenceLanguage"]!.GetValue<string>());
        Assert.Equal(new[] { "R09", "R10" }, evidence["caseIds"]!.AsArray()
            .Select(item => item!.GetValue<string>()).ToArray());
        Assert.Equal("https://www.collinsdictionary.com/dictionary/english-german/take",
            evidence["source"]!["url"]!.GetValue<string>());
        Assert.Equal("opened_page_checked", evidence["source"]!["retrievalStatus"]!.GetValue<string>());
        var candidates = evidence["candidates"]!.AsArray();
        Assert.Equal(33, candidates.Count);
        Assert.Equal(33, candidates.Select(item => item!["lemma"]!.GetValue<string>())
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(33, evidence["minimumDistinctOwners"]!.GetValue<int>());
        Assert.All(candidates, item =>
        {
            Assert.Equal("verb", item!["partOfSpeechCode"]!.GetValue<string>());
            Assert.Equal("word", item["entryKind"]!.GetValue<string>());
            Assert.StartsWith("TRANSITIVE VERB/", item["sourceSection"]!.GetValue<string>());
        });
        Assert.True(candidates.Count <= DictionaryQueryCapacity.MaximumCandidates);
        Assert.True(Pages(candidates.Count) <= DictionaryQueryCapacity.MaximumPages);
        Assert.Equal(DictionaryQueryCapacity.PriorOptionalLimitsVersion, evidence["currentPolicy"]!["limitsVersion"]!.GetValue<string>());
        Assert.Equal(600, evidence["currentPolicy"]!["optionalBundleSeconds"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(false, 174, 348, 1020)]
    [InlineData(true, 207, 414, 1200)]
    public void OptimisticColdWholeFlowExceedsTheSameRootEvenWithoutAssessments(
        bool includeAssessment, int expectedJobs, int expectedCalls, int expectedSeconds)
    {
        var evidence = Read();
        var owners = evidence["minimumDistinctOwners"]!.GetValue<int>();
        var jobs = Pages(owners) + owners * (2 + 3 + (includeAssessment ? 1 : 0));
        var calls = jobs * 2;
        var rate = evidence["currentPolicy"]!["maximumHttpCallsPerRollingMinute"]!.GetValue<int>();
        var elapsed = ((calls - 1) / rate) * 60;
        var root = Root();
        Assert.Equal(expectedJobs, jobs);
        Assert.Equal(expectedCalls, calls);
        Assert.Equal(expectedSeconds, elapsed);
        Assert.Equal(TimeSpan.FromSeconds(900), root.ExpiresAtUtc - root.RequestedAtUtc);
        Assert.True(TimeSpan.FromSeconds(elapsed) > root.ExpiresAtUtc - root.RequestedAtUtc);
        Assert.True(jobs <= DictionaryQueryCapacity.MaximumRetainedJobs);
        Assert.True(calls <= DictionaryQueryCapacity.MaximumRetainedAttempts);
        if (!includeAssessment)
        {
            Assert.Equal(jobs, evidence["optimisticColdWholeFlow"]!["totalStageJobs"]!.GetValue<int>());
            Assert.Equal(calls, evidence["optimisticColdWholeFlow"]!["totalHttpCalls"]!.GetValue<int>());
            Assert.Equal(elapsed, evidence["optimisticColdWholeFlow"]!["minimumElapsedSeconds"]!.GetValue<int>());
        }
    }

    [Fact]
    public void IndividuallyFeasibleOptionalBundleDoesNotResetItsParentRoot()
    {
        var owners = Read()["minimumDistinctOwners"]!.GetValue<int>();
        var optionalCalls = owners * 3 * 2;
        var minimumOptionalSeconds = ((optionalCalls - 1) / 20) * 60;
        var root = Root();
        var optimisticCoreCalls = (Pages(owners) + owners * 2) * 2;
        var earliestCore = root.RequestedAtUtc.AddSeconds(((optimisticCoreCalls - 1) / 20) * 60);
        var requestedDeadline = earliestCore.AddSeconds(600);
        var optionalDeadline = requestedDeadline < root.ExpiresAtUtc ? requestedDeadline : root.ExpiresAtUtc;
        Assert.Equal(198, optionalCalls);
        Assert.Equal(540, minimumOptionalSeconds);
        Assert.True(minimumOptionalSeconds <= 600);
        Assert.Equal(root.ExpiresAtUtc, optionalDeadline);
        Assert.True(optionalDeadline - earliestCore < TimeSpan.FromSeconds(minimumOptionalSeconds));
    }

    [Fact]
    public async Task OptimisticBurstScheduleStillHonorsTheActualTwentyCallLimiter()
    {
        var jobs = Read()["optimisticColdWholeFlow"]!["totalStageJobs"]!.GetValue<int>();
        var clock = new OpenAiDictionaryTestRig.TestClock();
        var start = clock.GetUtcNow();
        var limiter = new OpenAiDictionaryCallLimiter(clock);
        var physicalCalls = 0;
        for (var index = 0; index < jobs; index++)
        {
            if (index > 0 && index % 10 == 0) clock.Advance(60);
            using var rig = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
            await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
            Assert.Equal(2, rig.Calls.Count);
            Assert.Single(rig.Calls, call => call.IsCount);
            physicalCalls += rig.Calls.Count;
        }
        Assert.Equal(348, physicalCalls);
        Assert.Equal(TimeSpan.FromSeconds(1020), clock.GetUtcNow() - start);
    }

    [Fact]
    public void EvidenceCannotPassEitherFrozenReferenceReader()
    {
        var text = Read().ToJsonString();
        Assert.False(DictionaryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
        Assert.False(DictionaryQueryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
    }

    private static int Pages(int owners) =>
        (owners + DictionaryQueryCapacity.CandidatesPerPage - 1) / DictionaryQueryCapacity.CandidatesPerPage;

    private static (DateTime RequestedAtUtc, DateTime ExpiresAtUtc) Root()
    {
        var now = new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);
        return (now, now.AddSeconds(Read()["currentPolicy"]!["wholeRootSeconds"]!.GetValue<int>()));
    }

    private static JsonObject Read()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Fixtures", "DictionaryEvaluation",
                "german-verb-v1.take-whole-flow.lower-bound.json");
            if (File.Exists(path)) return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The checked whole-flow lower-bound evidence was not found.");
    }
}

