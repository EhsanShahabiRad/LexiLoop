using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryIncompleteDiscoveryTests
{
    private static readonly DictionaryAiLexicalIdentity Identity =
        new(DictionaryAiLexicalIdentity.Profile, "simple");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly DictionaryQueryDiscoveryContract contract = new();

    [Fact]
    public void ExplicitUniqueLegacyOwnerCanBeResolvedWithoutChangingStoredContext()
    {
        var request = Request();
        var result = Result(request);
        var read = contract.ReadResponse(request, JsonSerializer.Serialize(result, Json));
        Assert.Single(contract.ValidateResult(request, read).NovelCandidates);
        Assert.Null(request.ExistingData.Single().LexicalIdentity);
        Assert.Equal("legacy_owner", read.Data!.Candidates.Single().ExistingLexemeRef);
        Assert.Equal(Identity, read.Data.Candidates.Single().LexicalIdentity);
    }

    [Fact]
    public void HistoricalV2ReaderStillRejectsAnUnresolvedLegacyBinding()
    {
        var page = Request();
        var request = new DictionaryAiIdentityQueryRequest(page.QueryText, "de", "de", "en",
            "de-verb-v1", page.ExistingData);
        var result = Result(page);
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiIdentityContract().ValidateResult(
            request, new(request.SchemaVersion, request.Stage, "completed",
                new("word", result.Data!.Candidates), [], null)));
    }

    [Theory]
    [InlineData("new_instead_of_existing")]
    [InlineData("forged_reference")]
    [InlineData("wrong_lemma")]
    [InlineData("missing_identity")]
    [InlineData("unknown_variant")]
    [InlineData("two_unknown_siblings")]
    [InlineData("known_and_unknown_siblings")]
    [InlineData("same_owner_twice")]
    [InlineData("new_variant_beside_unknown_owner")]
    public void MissingMetadataCannotBypassReferencesAmbiguityOrDeduplication(string failure)
    {
        var request = Request();
        var result = Result(request);
        var candidate = result.Data!.Candidates.Single();
        switch (failure)
        {
            case "new_instead_of_existing": candidate = candidate with { ExistingLexemeRef = null }; break;
            case "forged_reference": candidate = candidate with { ExistingLexemeRef = "not_supplied" }; break;
            case "wrong_lemma": candidate = candidate with { Lemma = "gehen" }; break;
            case "missing_identity": candidate = candidate with { LexicalIdentity = null }; break;
            case "unknown_variant": candidate = candidate with
                { LexicalIdentity = new(DictionaryAiLexicalIdentity.Profile, "unknown") }; break;
            case "two_unknown_siblings":
                request = request with { ExistingData = [.. request.ExistingData,
                    new("another_owner", "sehen", "verb", "word", null)] }; break;
            case "known_and_unknown_siblings":
                request = request with { ExistingData = [.. request.ExistingData,
                    new("another_owner", "sehen", "verb", "word", Identity)] }; break;
            case "same_owner_twice":
                result = result with { Data = result.Data with { Candidates =
                    [candidate, candidate with { CandidateRef = "second_candidate",
                        LexicalIdentity = new(DictionaryAiLexicalIdentity.Profile, "separable_prefix_stress") }] } };
                break;
            case "new_variant_beside_unknown_owner":
                result = result with { Data = result.Data with { Candidates =
                    [candidate, candidate with { CandidateRef = "second_candidate", ExistingLexemeRef = null,
                        LexicalIdentity = new(DictionaryAiLexicalIdentity.Profile, "separable_prefix_stress") }] } };
                break;
        }
        if (failure is not ("same_owner_twice" or "new_variant_beside_unknown_owner"))
            result = result with { Data = result.Data with { Candidates = [candidate] } };
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, result));
    }

    [Fact]
    public void AResolvedLegacyOwnerDoesNotPreventAnIndependentNewLemma()
    {
        var request = Request();
        var result = Result(request);
        result = result with { Data = result.Data! with { Candidates =
            [.. result.Data.Candidates, new("gehen", "verb", "word", "inflected_form", "sehen",
                "another_candidate", null, Identity)] } };
        Assert.Equal(2, contract.ValidateResult(request, result).NovelCandidates.Count);
    }

    [Fact]
    public void KnownIdentityConflictsRemainInvalid()
    {
        var request = Request() with { ExistingData =
            [new("legacy_owner", "sehen", "verb", "word",
                new(DictionaryAiLexicalIdentity.Profile, "separable_prefix_stress"))] };
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, Result(request)));
    }

    private static DictionaryQueryDiscoveryRequest Request() =>
        new("sehen", "de", "de", "en", "de-verb-v1", "page_1", 1, 4, 64, [],
            [new("legacy_owner", "sehen", "verb", "word", null)]);

    private static DictionaryQueryDiscoveryResult Result(DictionaryQueryDiscoveryRequest request) =>
        new(request.SchemaVersion, request.Stage, "completed",
            new("word", "page_1", 1, "exhausted",
                [new("sehen", "verb", "word", "headword", "sehen",
                    "candidate_1", "legacy_owner", Identity)]), [], null);
}

