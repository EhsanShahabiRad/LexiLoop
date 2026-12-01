using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoreQualityScopeTests
{
    private const string CapturedMachenDiscovery = """
        {"schemaVersion":"lexiloop-ai-query-discovery-page-v3","stage":"query_resolution","status":"completed","data":{"inputKind":"word","pageReference":"page_1","pageNumber":1,"continuation":"exhausted","candidates":[{"lemma":"machen","partOfSpeechCode":"verb","entryKind":"word","matchType":"headword","matchedText":"machen","candidateRef":"candidate_1","existingLexemeRef":"lexeme_1","lexicalIdentity":{"profileVersion":"de-verb-lexical-identity-v1","variantCode":"simple"}}]},"correctionProposals":[],"reasonCode":null}
        """;

    [Fact]
    public void CapturedMachenDiscoveryPassesItsOwnValidationAndThePersistenceQualityBoundary()
    {
        var request = new DictionaryQueryDiscoveryRequest("machen", "de", "de", "en", "de-verb-v1",
            "page_1", 1, 4, DictionaryQueryCapacity.MaximumCandidates, [],
            [new("lexeme_1", "machen", "verb", "word", null)]);
        var contract = new DictionaryQueryDiscoveryContract();
        var result = contract.ReadResponse(request, CapturedMachenDiscovery);
        var page = contract.ValidateResult(request, result);
        Assert.Equal("machen", Assert.Single(page.NovelCandidates).Lemma);
        Assert.True(page.Exhausted);
        var work = DictionaryCorrectionContractTests.Work(request) with { LexemeId = null };
        var original = DictionaryAiCoreQualityContract.Payload(result);

        Assert.False(DictionaryAiCoreQualityContract.Required(result));
        DictionaryAiCoreQualityContract.RequireApproval(work, result);
        Assert.Same(result, DictionaryAiCoreQualityContract.FreezeForPersistence(work, result));
        Assert.Null(work.CoreQualityApproval);
        Assert.Equal(original, DictionaryAiCoreQualityContract.Payload(result));

        var wrongPage = CapturedMachenDiscovery.Replace("\"pageReference\":\"page_1\"", "\"pageReference\":\"page_2\"");
        Assert.Throws<DictionaryAiContractException>(() => contract.ReadResponse(request, wrongPage));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidLegacyAndIdentityDiscoveryDoNotRequireCoreApproval(bool identity)
    {
        object request;
        object result;
        if (identity)
        {
            var query = new DictionaryAiIdentityQueryRequest("machen", "de", "de", "en", "de-verb-v1", []);
            request = query;
            result = new DictionaryAiIdentityQueryResult(query.SchemaVersion, query.Stage, "completed",
                new("word", [new("machen", "verb", "word", "headword", "machen", "candidate_1", null,
                    new(DictionaryAiLexicalIdentity.Profile, "simple"))]), [], null);
        }
        else
        {
            var query = new DictionaryAiQueryResolutionRequest("machen", "de", "de", "en", "de-verb-v1", []);
            request = query;
            result = new DictionaryAiQueryResolutionResult(query.SchemaVersion, query.Stage, "completed",
                new("word", [new("machen", "verb", "word", "headword", "machen")]), [], null);
        }
        var work = DictionaryCorrectionContractTests.Work(request) with { LexemeId = null };
        DictionaryAiRuntimeValidation.Validate(work, result);

        Assert.False(DictionaryAiCoreQualityContract.Required(result));
        DictionaryAiCoreQualityContract.RequireApproval(work, result);
        Assert.Same(result, DictionaryAiCoreQualityContract.FreezeForPersistence(work, result));
        Assert.Null(work.CoreQualityApproval);
    }

    [Theory]
    [InlineData("sense_v1")]
    [InlineData("sense_v2")]
    [InlineData("translation_v1")]
    [InlineData("translation_v2")]
    [InlineData("coverage_v1")]
    [InlineData("coverage_v2")]
    [InlineData("coverage_v3")]
    public void EveryCoreFamilyStillRejectsUnapprovedAdditionsButSkipsEmptyAdditions(string family)
    {
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        var additions = CoreResult(family, true);
        Assert.True(DictionaryAiCoreQualityContract.Required(additions));
        var error = Assert.Throws<DictionaryAiProviderException>(() =>
            DictionaryAiCoreQualityContract.FreezeForPersistence(work, additions));
        Assert.Equal("no_supported_result", error.ReasonCode);

        var unchanged = CoreResult(family, false);
        Assert.False(DictionaryAiCoreQualityContract.Required(unchanged));
        Assert.Same(unchanged, DictionaryAiCoreQualityContract.FreezeForPersistence(work, unchanged));
    }

    [Theory]
    [InlineData("coverage_v1")]
    [InlineData("coverage_v2")]
    [InlineData("coverage_v3")]
    public void TranslationOnlyCoverageAdditionsStillRequireCoreApproval(string family)
    {
        var result = CoreResult(family, true, translationsOnly: true);
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        Assert.True(DictionaryAiCoreQualityContract.Required(result));
        Assert.Equal("no_supported_result", Assert.Throws<DictionaryAiProviderException>(() =>
            DictionaryAiCoreQualityContract.RequireApproval(work, result)).ReasonCode);
    }

    private static object CoreResult(string family, bool additions, bool translationsOnly = false)
    {
        DictionaryAiNewSense[] senses = additions && !translationsOnly
            ? [new("etwas herstellen", "de", null, null, null)] : [];
        DictionaryAiNewTranslation[] translations = additions
            ? [new("sense_1", "make", "en", null, null, null)] : [];
        if (family.StartsWith("sense_", StringComparison.Ordinal))
            return new DictionaryAiSenseInventoryResult(family == "sense_v1"
                    ? DictionaryAiEnrichmentContract.SenseInventorySchemaVersion
                    : DictionaryAiIdentityContract.Schema("sense_inventory"),
                "sense_inventory", "completed", new(["sense_1"], senses), [], null);
        if (family.StartsWith("translation_", StringComparison.Ordinal))
            return new DictionaryAiTranslationCompletionResult(family == "translation_v1"
                    ? DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion
                    : DictionaryAiIdentityContract.Schema("translation_completion"),
                "translation_completion", "completed", new([], translations), [], null);
        var data = new DictionaryCoreCoverageData("assessed", ["sense_1"],
            senses.Select(sense => new DictionaryCoreCoverageSense("new_sense_1", sense)).ToArray(),
            [], translations);
        return family switch
        {
            "coverage_v1" => new DictionaryCoreCoverageResult(DictionaryCoreCoverageContract.SchemaVersion,
                "sense_inventory", "completed", data, [], null),
            "coverage_v2" => new DictionaryCoreCoverageResult(DictionaryAiIdentityContract.CoverageSchema,
                "sense_inventory", "completed", data, [], null),
            "coverage_v3" => new DictionaryCoreCoverageDiagnosticResult(DictionaryCoreCoverageDiagnosticsContract.SchemaVersion,
                "sense_inventory", "completed", data, [], null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(family))
        };
    }
}

