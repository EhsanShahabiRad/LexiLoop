using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoverageDiagnosticsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid German = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid English = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Verb = Guid.Parse("00000000-0000-0000-0000-000000000003");

    [Fact]
    public void CurrentQueryContextPreservesSenseQualifiersWithoutRawMetadataOrCanonicalMutation()
    {
        var owner = new Word("machen", German).AddLexeme(Verb);
        var sense = owner.AddSense(featuresJson: """{"tags":["colloquial","dative","private-source"],"grammar":{"reflexive":true,"impersonal":false,"transitivity":["unknown"]},"privateSource":"excluded"}""");
        sense.AddTranslation(English, "to fare");
        var original = sense.FeaturesJson;
        var store = new EfDictionaryAiRuntimeStore(new DbContextOptionsBuilder<LexiLoopDbContext>().Options, new Clock());
        var request = (DictionaryAiIdentityStageRequest)typeof(EfDictionaryAiRuntimeStore)
            .GetMethod("BuildQueryCoverageRequest", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(store,
                [owner, English, new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, "simple"),
                    DictionaryCoreCoverageDiagnosticsContract.SchemaVersion])!;
        new DictionaryAiIdentityContract().ValidateRequest(request);
        var supplied = request.ExistingData.GetProperty("senses")[0];
        Assert.Equal("to fare", supplied.GetProperty("definitionText").GetString());
        Assert.Equal("en", supplied.GetProperty("definitionLanguage").GetString());
        var qualifiers = supplied.GetProperty("qualifiers");
        Assert.True(qualifiers.GetProperty("reflexive").GetBoolean());
        Assert.False(qualifiers.GetProperty("impersonal").GetBoolean());
        Assert.Equal("dative", qualifiers.GetProperty("usageConstraints")[0].GetString());
        Assert.Equal("unknown", qualifiers.GetProperty("transitivity")[0].GetString());
        Assert.DoesNotContain("privateSource", request.ExistingData.GetRawText());
        Assert.DoesNotContain("private-source", request.ExistingData.GetRawText());
        Assert.Equal(original, sense.FeaturesJson);
        Assert.Null(sense.DefinitionText);
        Assert.Null(sense.DefinitionLanguageId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("{broken")]
    [InlineData("{\"grammar\":{\"reflexive\":null,\"impersonal\":\"false\",\"transitivity\":42}}")]
    [InlineData("{\"grammar\":{\"reflexive\":true,\"reflexive\":false}}")]
    public void MissingMalformedOrAmbiguousHintsRemainUnknown(string? features)
    {
        var owner = new Word("machen", German).AddLexeme(Verb);
        var sense = owner.AddSense(featuresJson: features);
        var helper = typeof(EfDictionaryAiRuntimeStore).Assembly.GetType("LexiLoop.Infrastructure.Dictionary.DictionarySenseMetadata")!;
        var qualifiers = (DictionaryCoverageSenseQualifiers)helper.GetMethod("Qualifiers", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [sense])!;
        Assert.Null(qualifiers.Reflexive);
        Assert.Null(qualifiers.Impersonal);
        Assert.Empty(qualifiers.Transitivity);
        Assert.Empty(qualifiers.UsageConstraints);
    }

    [Fact]
    public async Task ValidDiagnosisHasOwnedReferencesAndRequiresARealReviewCaptureStore()
    {
        var request = Request();
        var work = DictionaryCorrectionContractTests.Work(request);
        var outcome = new DictionaryCorrectionContract().ReadResponse(work,
            JsonSerializer.Serialize(Uncertain(), Json), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid());
        var review = Assert.IsType<DictionaryAiUncertaintyReviewRequired>(outcome);
        Assert.Equal("missing_context", review.FailureDetails.Category);
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => DictionaryCorrectionExecution.UnwrapAsync(
            work, outcome, null!, CancellationToken.None));
        Assert.Equal("persistence_unavailable", exception.ReasonCode);
        Assert.Same(review.FailureDetails, exception.FailureDetails);
    }

    [Theory]
    [InlineData("missing_details")]
    [InlineData("foreign_ref")]
    [InlineData("duplicate_ref")]
    [InlineData("wrong_category")]
    [InlineData("unknown_evidence")]
    [InlineData("missing_evidence")]
    [InlineData("long_summary")]
    [InlineData("control_summary")]
    [InlineData("extra_field")]
    [InlineData("nonnull_data")]
    [InlineData("correction")]
    public void InvalidDiagnosticsNeverBecomeAcceptedDataOrAnExecutableCorrection(string mutation)
    {
        var node = JsonSerializer.SerializeToNode(Uncertain(), Json)!.AsObject();
        var details = node["failureDetails"]!.AsObject();
        if (mutation == "missing_details") node.Remove("failureDetails");
        if (mutation == "foreign_ref") details["affectedRefs"] = new JsonArray("foreign_sense");
        if (mutation == "duplicate_ref") details["affectedRefs"] = new JsonArray("sense_1", "sense_1");
        if (mutation == "wrong_category") details["category"] = "approve_now";
        if (mutation == "unknown_evidence") details["missingEvidence"] = new JsonArray("private_raw_database");
        if (mutation == "missing_evidence") details["missingEvidence"] = new JsonArray();
        if (mutation == "long_summary") details["summary"] = new string('x', 513);
        if (mutation == "control_summary") details["summary"] = "bad\u0000text";
        if (mutation == "extra_field") details["confidence"] = 1;
        if (mutation == "nonnull_data") node["data"] = new JsonObject();
        if (mutation == "correction") node["correctionProposals"] = new JsonArray(new JsonObject
        { ["targetRef"] = "sense_1", ["reasonCode"] = "uncertain_content", ["proposedText"] = null, ["proposedLanguage"] = null });
        var outcome = new DictionaryCorrectionContract().ReadResponse(DictionaryCorrectionContractTests.Work(Request()),
            node.ToJsonString(), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid());
        var rejected = Assert.IsType<DictionaryAiRejectedStage>(outcome);
        Assert.Null(rejected.FailureDetails);
    }

    [Fact]
    public void CompletedV3ReusesStrictCoverageAccountingWithoutChangingV1OrV2Readers()
    {
        var request = Request();
        var result = new DictionaryCoreCoverageDiagnosticResult(request.SchemaVersion, request.Stage, "completed",
            new("assessed", ["sense_1"], [], ["translation_1"], []), [], null, null);
        var work = DictionaryCorrectionContractTests.Work(request);
        Assert.IsType<DictionaryAiAcceptedStage>(new DictionaryCorrectionContract().ReadResponse(work,
            JsonSerializer.Serialize(result, Json), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));
        DictionaryAiRuntimeValidation.Validate(work, result);
        var semantic = Assert.IsType<DictionaryCoreCoverageResult>(DictionaryAiIdentityContract.SemanticResult(result));
        new DictionaryCoreCoverageContract().ValidateResult((DictionaryCoreCoverageRequest)request.LegacyRequest, semantic);
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageDiagnosticsContract().ValidateResult(
            request, result with { FailureDetails = Uncertain().FailureDetails }, false));

        var old = DictionaryAiIdentityStageRequest.Create(request.LegacyRequest, request.LexicalIdentity);
        var node = JsonSerializer.SerializeToNode(Uncertain(), Json)!;
        node["schemaVersion"] = old.SchemaVersion;
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiIdentityContract().ReadReviewResponse(old, node.ToJsonString()));
        node["schemaVersion"] = DictionaryCoreCoverageContract.SchemaVersion;
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageContract()
            .ReadReviewResponse((DictionaryCoreCoverageRequest)request.LegacyRequest, node.ToJsonString()));
        Assert.DoesNotContain("qualifiers", old.ExistingData.GetRawText());
    }

    [Fact]
    public async Task RealAdapterCountsStrictDiagnosticSchemaAndSettlesOneReviewableGeneration()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(Uncertain(), Json)).ToJsonString()));
        var work = DictionaryCorrectionContractTests.Work(Request());
        var review = Assert.IsType<DictionaryAiUncertaintyReviewRequired>(await rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Equal("missing_context", review.FailureDetails.Category);
        Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
        var count = JsonNode.Parse(rig.Calls[0].Body)!;
        var generation = JsonNode.Parse(rig.Calls[1].Body)!;
        Assert.Equal(count["input"]!.GetValue<string>(), generation["input"]!.GetValue<string>());
        Assert.Equal(count["text"]!.ToJsonString(), generation["text"]!.ToJsonString());
        var schema = count["text"]!["format"]!["schema"]!;
        Assert.Contains("failureDetails", schema.ToJsonString());
        Assert.Contains("affectedRefs", schema.ToJsonString());
        Assert.False(schema["additionalProperties"]!.GetValue<bool>());
        var instructions = count["instructions"]!.GetValue<string>();
        Assert.Contains("unverified semantic hints", instructions);
        Assert.Contains("failureDetails", instructions);
    }

    [Fact]
    public void RequestCannotInventQualifiersOrMutateEvidenceAfterSnapshotCreation()
    {
        var request = Request();
        var json = JsonNode.Parse(request.ExistingData.GetRawText())!;
        json["senses"]![0]!["qualifiers"]!["reflexive"] = false;
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiIdentityContract()
            .ValidateRequest(request with { ExistingData = JsonSerializer.SerializeToElement(json) }));
        Assert.Throws<DictionaryAiContractException>(() => DictionaryCoreCoverageDiagnosticsContract.Create(
            (DictionaryCoreCoverageRequest)request.LegacyRequest, request.LexicalIdentity,
            [new("foreign_sense", new(null, null, [], []))]));
    }

    internal static DictionaryAiIdentityStageRequest Request()
    {
        var core = new DictionaryCoreCoverageRequest("machen", "de", "de", "en", "de-verb-v1",
            new("lexeme_1", "machen", "verb", "word",
                [new("sense_1", "to fare", "en", null, null, null,
                    [new("translation_1", "to fare", "en", null, null)])]));
        return DictionaryCoreCoverageDiagnosticsContract.Create(core,
            new(DictionaryAiLexicalIdentity.Profile, "simple"), [new("sense_1", new(true, null, ["unknown"], []))]);
    }

    internal static DictionaryCoreCoverageDiagnosticResult Uncertain() =>
        new(DictionaryCoreCoverageDiagnosticsContract.SchemaVersion, "sense_inventory", "uncertain", null, [],
            "insufficient_confidence", new("missing_context", ["sense_1"], ["usage_pattern"],
                "The supplied gloss does not distinguish the intended usage pattern."));

    private sealed class Clock : LexiLoop.Application.Common.Interfaces.IDateTimeProvider
    { public DateTime UtcNow => DateTime.UtcNow; }
}

