using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoverageReconciliationTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task EnglishGlossInventoryRequiresIndependentQualityBeforeNewCoreCanCommit()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        var original = JsonSerializer.Serialize(request, Json);
        Reply(rig, Completed(request));
        var outcome = await rig.Provider.ExecuteForReviewAsync(await rig.WorkAsync(request), CancellationToken.None);
        var accepted = Assert.IsType<DictionaryAiAcceptedStage>(outcome);
        var result = Assert.IsType<DictionaryCoreCoverageDiagnosticResult>(accepted.Result);
        Assert.Equal(22, result.Data!.AcceptedSenseRefs.Count);
        Assert.Equal(22, result.Data.AcceptedTranslationRefs.Count);
        Assert.Single(result.Data.NewSenses);
        Assert.Single(result.Data.NewTranslations);
        Assert.Equal(original, JsonSerializer.Serialize(request, Json));
        Assert.Equal(2, rig.Calls.Count(call => !call.IsCount));
        Assert.Equal(4, rig.Calls.Count);
        var usage = Assert.Single(rig.Provider.Usage, item => item.SchemaVersion == request.SchemaVersion);
        Assert.True(usage.IsSettled);
        Assert.Equal("lexiloop-openai-core-coverage-prompt-v3.1", usage.PromptVersion);
        var count = JsonNode.Parse(rig.Calls[0].Body)!;
        var generation = JsonNode.Parse(rig.Calls[1].Body)!;
        Assert.Equal(count["input"]!.GetValue<string>(), generation["input"]!.GetValue<string>());
        Assert.Equal(count["instructions"]!.GetValue<string>(), generation["instructions"]!.GetValue<string>());
        Assert.Equal(count["text"]!.ToJsonString(), generation["text"]!.ToJsonString());
        var instructions = generation["instructions"]!.GetValue<string>();
        Assert.Contains("First inventory pass:", instructions);
        Assert.Contains("Then reconciliation pass:", instructions);
        Assert.Contains("overlap alone", instructions);
        Assert.Contains("Any correction still blocks ALL additions and freshness", instructions);
        Assert.Contains("Never certify coverage to avoid uncertainty", instructions);
    }

    [Fact]
    public async Task TargetedAmbiguityRetainsReviewGateEvenWhenMissingContentWasProposed()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        var result = Completed(request);
        result = result with
        {
            Data = result.Data! with { AcceptedSenseRefs = result.Data.AcceptedSenseRefs.Skip(1).ToArray() },
            CorrectionProposals = [new("sense_1", "uncertain_content", null, null)]
        };
        Reply(rig, result);
        var work = DictionaryCorrectionContractTests.Work(request);
        var review = Assert.IsType<DictionaryAiReviewRequired>(await rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Same(work, review.Work);
        Assert.Equal("sense_1", Assert.Single(review.Suggestions).TargetRef);
        Assert.Equal("uncertain_content", review.Suggestions[0].ReasonCode);
        var semantic = DictionaryCoreCoverageDiagnosticsContract.Semantic(result);
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageContract()
            .ValidateResult((DictionaryCoreCoverageRequest)request.LegacyRequest, semantic));
        Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Fact]
    public async Task OmittedReferenceStillRejectsAnOtherwiseCompletedInventory()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        var result = Completed(request);
        Reply(rig, result with { Data = result.Data! with { AcceptedSenseRefs = result.Data.AcceptedSenseRefs.Skip(1).ToArray() } });
        var rejected = Assert.IsType<DictionaryAiRejectedStage>(await rig.Provider.ExecuteForReviewAsync(
            DictionaryCorrectionContractTests.Work(request), CancellationToken.None));
        Assert.Equal("incomplete_assessment", rejected.ReasonCode);
        Assert.Null(rejected.FailureDetails);
        Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Fact]
    public async Task UnresolvedWholeInventoryStillReturnsOwnedDiagnosisWithoutAdditions()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        var details = new DictionaryCoverageFailureDetails("coverage_scope_unclear", ["lexeme_1"],
            ["sense_definition"], "The supplied senses do not distinguish two incompatible ownership interpretations.");
        Reply(rig, new DictionaryCoreCoverageDiagnosticResult(request.SchemaVersion, request.Stage,
            "uncertain", null, [], "insufficient_confidence", details));
        var review = Assert.IsType<DictionaryAiUncertaintyReviewRequired>(await rig.Provider.ExecuteForReviewAsync(
            DictionaryCorrectionContractTests.Work(request), CancellationToken.None));
        Assert.Equal(details.Summary, review.FailureDetails.Summary);
        Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HistoricalCoverageRequestsKeepTheirOldPromptsAndWireShape(bool identity)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var current = Request();
        var core = (DictionaryCoreCoverageRequest)current.LegacyRequest;
        object request = identity ? DictionaryAiIdentityStageRequest.Create(core, current.LexicalIdentity) : core;
        var schema = identity ? DictionaryAiIdentityContract.CoverageSchema : DictionaryCoreCoverageContract.SchemaVersion;
        var currentResult = Completed(current);
        Reply(rig, new DictionaryCoreCoverageResult(schema, "sense_inventory", "completed", currentResult.Data, [], null));
        Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteForReviewAsync(
            await rig.WorkAsync(request), CancellationToken.None));
        var body = JsonNode.Parse(rig.Calls.Single(call => !call.IsCount && !call.IsQuality).Body)!;
        Assert.DoesNotContain("First inventory pass:", body["instructions"]!.GetValue<string>());
        Assert.DoesNotContain("qualifiers", body["input"]!.GetValue<string>());
        Assert.DoesNotContain("failureDetails", body["text"]!.ToJsonString());
        Assert.NotEqual(DictionaryCoreCoverageDiagnosticsContract.PromptVersion,
            Assert.Single(rig.Provider.Usage, item => item.SchemaVersion == schema).PromptVersion);
    }

    private static DictionaryAiIdentityStageRequest Request()
    {
        var senses = Enumerable.Range(1, 22).Select(index => new DictionaryAiSenseContext(
            $"sense_{index}", index % 2 == 0 ? "to do" : "to perform", "en", null, null, null,
            [new($"translation_{index}", index % 2 == 0 ? "do" : "perform", "en", null, null)])).ToArray();
        var core = new DictionaryCoreCoverageRequest("machen", "de", "de", "en", "de-verb-v1",
            new("lexeme_1", "machen", "verb", "word", senses));
        return DictionaryCoreCoverageDiagnosticsContract.Create(core,
            new(DictionaryAiLexicalIdentity.Profile, "simple"),
            senses.Select(sense => new DictionaryCoverageSenseEvidence(sense.Reference, new(null, null, [], []))).ToArray());
    }

    private static DictionaryCoreCoverageDiagnosticResult Completed(DictionaryAiIdentityStageRequest request)
    {
        var core = (DictionaryCoreCoverageRequest)request.LegacyRequest;
        return new(request.SchemaVersion, request.Stage, "completed",
            new("assessed", core.ExistingData.Senses.Select(sense => sense.Reference).ToArray(),
                [new("new_sense_1", new("etwas herstellen", "de", null, null, null))],
                core.ExistingData.Senses.SelectMany(sense => sense.Translations).Select(item => item.Reference).ToArray(),
                [new("new_sense_1", "produce", "en", null, null, null)]), [], null, null);
    }

    private static void Reply(OpenAiDictionaryTestRig rig, object result) =>
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                JsonSerializer.Serialize(result, result.GetType(), Json)).ToJsonString()));
}

