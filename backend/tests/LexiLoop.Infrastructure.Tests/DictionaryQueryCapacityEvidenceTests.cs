using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryCapacityEvidenceTests
{
    [Fact]
    public void CheckedLowerBoundExceedsCurrentCapacityWithoutClaimingACompleteBaseline()
    {
        var evidence = Read();
        Assert.Equal("R01", evidence["caseId"]!.GetValue<string>());
        Assert.Equal("go", evidence["request"]!["text"]!.GetValue<string>());
        Assert.Equal("en", evidence["request"]!["queryLanguage"]!.GetValue<string>());
        Assert.Equal("de", evidence["request"]!["learningLanguage"]!.GetValue<string>());
        Assert.Equal("en", evidence["request"]!["referenceLanguage"]!.GetValue<string>());
        Assert.True(evidence["lowerBoundOnly"]!.GetValue<bool>());
        Assert.False(evidence["eligibleForEvaluation"]!.GetValue<bool>());
        Assert.False(evidence["humanVerified"]!.GetValue<bool>());
        Assert.False(evidence["providerOutputUsedAsReference"]!.GetValue<bool>());
        var candidates = evidence["candidates"]!.AsArray();
        var count = evidence["minimumDistinctOwners"]!.GetValue<int>();
        Assert.Equal(18, count);
        Assert.Equal(count, candidates.Count);
        Assert.Equal(count, candidates.Select(item => item!["lemma"]!.GetValue<string>())
            .Distinct(StringComparer.Ordinal).Count());
        Assert.All(candidates, item =>
        {
            Assert.Equal("verb", item!["partOfSpeechCode"]!.GetValue<string>());
            Assert.Equal("word", item["entryKind"]!.GetValue<string>());
            Assert.StartsWith("INTRANSITIVE VERB/", item["sourceSection"]!.GetValue<string>());
        });
        Assert.Equal(16, evidence["approvedPolicy"]!["maximumCandidates"]!.GetValue<int>());
        Assert.Equal(4, evidence["approvedPolicy"]!["maximumPages"]!.GetValue<int>());
        Assert.Equal(4, evidence["approvedPolicy"]!["maximumCandidatesPerPage"]!.GetValue<int>());
        Assert.Equal(5, evidence["minimumPagesAtApprovedPageSize"]!.GetValue<int>());
        Assert.Equal(6, evidence["missingDimensions"]!.AsArray().Count);
        Assert.Equal("opened_page_checked", evidence["source"]!["retrievalStatus"]!.GetValue<string>());
        Assert.Equal("https://www.collinsdictionary.com/dictionary/english-german/go",
            evidence["source"]!["url"]!.GetValue<string>());
    }

    [Fact]
    public void R2AdmitsTheDistinctLowerBoundWithoutDeclaringItsFactsFrozen()
    {
        var reference = WithCapacityInventory();
        var gaps = DictionaryQueryEvaluationReferences.Validate(reference, DateTime.UtcNow, false);
        Assert.Empty(gaps);
        Assert.Equal(18, reference.LinguisticReference.Cases.Single(item => item.Id == "R01").RequiredLexemes.Count);
        Assert.Equal(60, reference.LinguisticReference.Cases.Count);
        Assert.Equal(48, reference.LinguisticReference.Cases.Count(item => item.Request is not null));
        Assert.All(reference.LinguisticReference.Cases.Where(item => item.Request is not null), item =>
        {
            Assert.Contains("cold", item.SnapshotIds);
            Assert.Contains("preloaded_usable", item.SnapshotIds);
        });
    }

    [Fact]
    public async Task CapacityEvidenceCannotAllocatePaidWorkOrPassEitherReferenceReader()
    {
        var text = Read().ToJsonString();
        Assert.False(DictionaryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
        Assert.False(DictionaryQueryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
        await Assert.ThrowsAsync<InvalidOperationException>(() => EvaluationCommand.RunQueryAsync(
            WithCapacityInventory() with { LimitsVersion = DictionaryQueryCapacity.LegacyLimitsVersion }, 1, new(1m), new()));
    }

    [Fact]
    public void R2FifthPagePassesButSeventeenthPageCannotResetTheSameOperationBoundary()
    {
        var contract = new DictionaryQueryDiscoveryContract();
        var seen = Read()["candidates"]!.AsArray().Take(16).Select((item, index) =>
            new DictionaryAiIdentityExistingLexeme("seen_" + index, item!["lemma"]!.GetValue<string>(),
                "verb", "word", new("de-verb-lexical-identity-v1", "simple"))).ToArray();
        var request = new DictionaryQueryDiscoveryRequest("go", "en", "de", "en", "de-verb-v1",
            "page_5", 5, 4, 48, seen, []);
        contract.ValidateRequest(request);
        Assert.Throws<DictionaryAiContractException>(() =>
            contract.ValidateRequest(request with { PageReference = "page_17", PageNumber = 17 }));
    }

    [Fact]
    public void HistoricalOptional180SecondCeilingCannotCoverTheCheckedColdLowerBound()
    {
        var owners = Read()["minimumDistinctOwners"]!.GetValue<int>();
        var minimumCalls = owners * 3 * 2;
        var minimumSeconds = ((minimumCalls - 1) / 20) * 60;
        Assert.Equal(108, minimumCalls);
        Assert.Equal(300, minimumSeconds);
        Assert.True(minimumSeconds > 180);
    }

    private static DictionaryQueryEvaluationReference WithCapacityInventory()
    {
        var reference = DictionaryQueryEvaluationTests.Reference();
        var linguistic = reference.LinguisticReference;
        var template = linguistic.Lexemes.Single(item => item.Lemma == "gehen");
        var owners = linguistic.Lexemes.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var required = new List<string>();
        var index = 0;
        foreach (var candidate in Read()["candidates"]!.AsArray())
        {
            var lemma = candidate!["lemma"]!.GetValue<string>();
            var existing = owners.Values.SingleOrDefault(item => item.Lemma == lemma && item.VariantCode == "simple");
            var id = existing?.Id ?? "synthetic_capacity_" + index++;
            var owner = existing ?? template with { Id = id, Lemma = lemma, AtomicForms = [] };
            owner = owner with
            {
                Senses = owner.Senses.Select((sense, position) =>
                    position == 0 ? sense with { EnglishAliases = [.. sense.EnglishAliases, "go"] } : sense).ToArray()
            };
            owners[id] = owner;
            required.Add(id);
        }
        var evidence = linguistic.Evidence.Select(item => item with
        {
            Owners = item.Owners.Concat(required).Distinct(StringComparer.Ordinal).ToArray()
        }).ToArray();
        return reference with
        {
            LinguisticReference = linguistic with
            {
                Lexemes = owners.Values.ToArray(), Evidence = evidence,
                Cases = linguistic.Cases.Select(item => item.Id == "R01"
                    ? item with { RequiredLexemes = required, AllowedLexemes = required } : item).ToArray()
            }
        };
    }

    private static JsonObject Read()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Fixtures", "DictionaryEvaluation",
                "german-verb-v1.query-capacity.lower-bound.json");
            if (File.Exists(path)) return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The checked capacity evidence was not found.");
    }
}
