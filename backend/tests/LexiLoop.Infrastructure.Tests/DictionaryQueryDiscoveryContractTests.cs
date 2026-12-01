using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryDiscoveryContractTests
{
    private readonly DictionaryQueryDiscoveryContract contract = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void FourNovelContinuingCandidatesAreNotExhaustion()
    {
        var request = Request();
        var result = Result(request, "more", ["gehen", "fahren", "fliegen", "reisen"]);
        var page = contract.ValidateResult(request, result);
        Assert.Equal(4, page.NovelCandidates.Count);
        Assert.False(page.Exhausted);
        Assert.Equal(0, page.DuplicateCount);
    }

    [Fact]
    public void FinalMixedPageDeduplicatesCompleteSeenIdentities()
    {
        var request = Request() with { PageReference = "page_2", PageNumber = 2, RemainingCandidateSlots = 60,
            SeenCandidates = new[] { "gehen", "fahren", "fliegen", "reisen" }.Select((lemma, index) =>
                new DictionaryAiIdentityExistingLexeme("seen_" + index, lemma, "verb", "word", Identity)).ToArray() };
        var page = contract.ValidateResult(request, Result(request, "exhausted", ["gehen", "laufen"]));
        Assert.Single(page.NovelCandidates);
        Assert.Equal("laufen", page.NovelCandidates[0].Lemma);
        Assert.Equal(1, page.DuplicateCount);
        Assert.True(page.Exhausted);
        Assert.Throws<DictionaryAiContractException>(() =>
            contract.ValidateResult(request, Result(request, "exhausted", ["gehen", "fahren"])));
    }

    [Fact]
    public void EmptyExhaustionIsValidButAnEmptyContinuingPageIsNot()
    {
        var request = Request();
        Assert.True(contract.ValidateResult(request, Result(request, "exhausted", [])).Exhausted);
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, Result(request, "more", [])));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, Result(request, "more", ["gehen"])));
    }

    [Fact]
    public void UnsupportedNonVerbRemainsAnExplicitCandidate()
    {
        var request = Request();
        var result = Result(request, "exhausted", ["gehen"]);
        result = result with { Data = result.Data! with { Candidates =
            [result.Data.Candidates[0], new("Haus", "noun", "word", "reference_translation", "go", "candidate_2", null, null)] } };
        Assert.Equal(2, contract.ValidateResult(request, result).NovelCandidates.Count);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("wrong_schema")]
    [InlineData("wrong_page")]
    [InlineData("correction")]
    [InlineData("duplicate_candidate")]
    [InlineData("null_candidate")]
    [InlineData("null_lemma")]
    public void StrictWholePageValidationRejectsMalformedOrIncompatibleOutput(string failure)
    {
        var request = Request();
        var root = JsonSerializer.SerializeToNode(Result(request, "exhausted", ["gehen"]), Json)!.AsObject();
        if (failure == "unknown") root["extra"] = true;
        if (failure == "wrong_schema") root["schemaVersion"] = DictionaryAiIdentityContract.Schema("query_resolution");
        if (failure == "wrong_page") root["data"]!["pageReference"] = "page_2";
        if (failure == "correction") root["correctionProposals"] = new JsonArray(new JsonObject { ["reason"] = "replace" });
        if (failure == "duplicate_candidate")
            root["data"]!["candidates"]!.AsArray().Add(root["data"]!["candidates"]![0]!.DeepClone());
        if (failure == "null_candidate") root["data"]!["candidates"]![0] = null;
        if (failure == "null_lemma") root["data"]!["candidates"]![0]!["lemma"] = null;
        var text = root.ToJsonString();
        if (failure == "duplicate") text = text.Insert(1, "\"stage\":\"query_resolution\",");
        Assert.Throws<DictionaryAiContractException>(() => contract.ReadResponse(request, text));
    }

    [Fact]
    public void PageAndCumulativeContextBoundsNeverReset()
    {
        var request = Request();
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request with { PageNumber = 17, PageReference = "page_17" }));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request with { MaxCandidates = 16 }));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request with { RemainingCandidateSlots = 1 }));
        var context = Enumerable.Range(0, 64).Select(index =>
            new DictionaryAiIdentityExistingLexeme("seen_" + index, "lemma" + index, "verb", "word", Identity)).ToArray();
        Assert.Throws<DictionaryAiContractException>(() =>
            contract.ValidateRequest(request with { SeenCandidates = context, RemainingCandidateSlots = 0, MaxCandidates = 0 }));
    }

    [Fact]
    public void FullR2ContextAndSixtyFourthOwnerAreValidatedWithoutRelaxingLegacyReaders()
    {
        var owners = Enumerable.Range(0, 64).Select(index =>
            new DictionaryAiIdentityExistingLexeme("owner_" + index, "lemma" + index, "verb", "word", Identity)).ToArray();
        var request = Request() with { PageReference = "page_16", PageNumber = 16,
            SeenCandidates = owners.Take(60).ToArray(), ExistingData = owners, RemainingCandidateSlots = 4 };
        var result = Result(request, "exhausted", owners.Skip(60).Select(owner => owner.Lemma).ToArray());
        result = result with { Data = result.Data! with { Candidates = result.Data.Candidates.Select((candidate, index) =>
            candidate with { ExistingLexemeRef = owners[index + 60].Reference }).ToArray() } };
        Assert.Equal(4, contract.ValidateResult(request, result).NovelCandidates.Count);
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiIdentityContract().ValidateRequest(
            new DictionaryAiIdentityQueryRequest(request.QueryText, "en", "de", "en", "de-verb-v1", owners)));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request with
        { ExistingData = [.. owners, owners[0] with { Reference = "owner_65", Lemma = "lemma65" }] }));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request with
        { ExistingData = owners.Select((owner, index) => index == 63 ? owner with { Reference = owners[0].Reference } : owner).ToArray() }));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, result with
        { Data = result.Data with { Candidates = [result.Data.Candidates[0], result.Data.Candidates[0]] } }));
        Assert.Equal(DictionaryQueryCapacity.LimitsVersion, DictionaryQueryDiscoveryContract.LimitsVersion);
    }

    [Fact]
    public void UnavailableIsNotEmptyCompletedOrAConfirmedNegative()
    {
        var request = Request();
        var result = new DictionaryQueryDiscoveryResult(request.SchemaVersion, request.Stage, "unavailable", null, [], "provider_unavailable");
        Assert.False(contract.ValidateResult(request, result).Exhausted);
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, result with { ReasonCode = "exception payload" }));
    }

    private static DictionaryAiLexicalIdentity Identity => new("de-verb-lexical-identity-v1", "simple");

    private static DictionaryQueryDiscoveryRequest Request() =>
        new("go", "en", "de", "en", "de-verb-v1", "page_1", 1, 4, 64, [], []);

    private static DictionaryQueryDiscoveryResult Result(DictionaryQueryDiscoveryRequest request,
        string continuation, string[] lemmas) =>
        new(request.SchemaVersion, request.Stage, "completed",
            new("word", request.PageReference, request.PageNumber, continuation,
                lemmas.Select((lemma, index) => new DictionaryAiIdentityCandidate(lemma, "verb", "word",
                    "reference_translation", request.QueryText, "candidate_" + (index + 1), null, Identity)).ToArray()), [], null);
}
