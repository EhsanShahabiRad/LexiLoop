using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiFailureSemanticsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("sense_inventory", false)]
    [InlineData("sense_inventory", true)]
    [InlineData("translation_completion", false)]
    [InlineData("translation_completion", true)]
    [InlineData("grammar_morphology", false)]
    [InlineData("grammar_morphology", true)]
    [InlineData("lexical_relations", false)]
    [InlineData("lexical_relations", true)]
    [InlineData("pronunciation", false)]
    [InlineData("pronunciation", true)]
    public void UncertaintyAndRefusalRetainTheirMeaningAcrossStageValidation(string stage, bool identity)
    {
        var fixture = OpenAiDictionaryTestRig.Batch();
        var (request, result) = stage switch
        {
            "sense_inventory" => ((object)fixture.SenseRequest, (object)fixture.SenseResult),
            "translation_completion" => (fixture.TranslationRequest, fixture.TranslationResult),
            "grammar_morphology" => (fixture.GrammarRequest, fixture.GrammarResult),
            "lexical_relations" => (fixture.RelationsRequest, fixture.RelationsResult),
            _ => (fixture.PronunciationRequest, fixture.PronunciationResult)
        };
        if (identity) request = DictionaryAiIdentityStageRequest.Create(request, new(DictionaryAiLexicalIdentity.Profile, "simple"));
        var schema = JsonSerializer.SerializeToElement(request, request.GetType(), Json).GetProperty("schemaVersion").GetString()!;
        AssertFailure(request, Failure(result, schema, "uncertain", "insufficient_confidence"), "insufficient_confidence");
        AssertFailure(request, Failure(result, schema, "refused", "provider_refusal"), "provider_refusal");
    }

    [Fact]
    public void CoverageAbstentionNeverBecomesAProviderOutageOrSuccessfulAssessment()
    {
        var context = OpenAiDictionaryTestRig.Batch().SenseRequest.ExistingData;
        var legacy = new DictionaryCoreCoverageRequest("anrufen", "de", "de", "en", "de-verb-v1",
            context with { Lemma = "anrufen" });
        var request = DictionaryAiIdentityStageRequest.Create(legacy,
            new(DictionaryAiLexicalIdentity.Profile, "separable_prefix_stress"));
        var uncertain = new DictionaryCoreCoverageResult(request.SchemaVersion, request.Stage, "uncertain", null, [], "insufficient_confidence");
        new DictionaryAiIdentityContract().ValidateResult(request, uncertain);
        AssertFailure(request, uncertain, "insufficient_confidence");
        AssertFailure(request, uncertain with { Status = "refused", ReasonCode = "provider_refusal" }, "provider_refusal");
        Assert.Throws<DictionaryAiContractException>(() => DictionaryAiRuntimeValidation.Validate(Work(request),
            uncertain with { Status = "completed", ReasonCode = null }));
        Assert.Throws<DictionaryAiContractException>(() => DictionaryAiRuntimeValidation.Validate(Work(request),
            uncertain with { ReasonCode = "provider_unavailable" }));
    }

    [Fact]
    public void BothQueryProtocolsPreserveUncertaintyInsteadOfReportingAnOutage()
    {
        var fixture = OpenAiDictionaryTestRig.Batch();
        AssertFailure(fixture.QueryRequest!, Failure(fixture.QueryResult!, fixture.QueryRequest!.SchemaVersion,
            "uncertain", "insufficient_confidence"), "insufficient_confidence");
        var request = new DictionaryAiIdentityQueryRequest("anrufen", "de", "de", "en", "de-verb-v1", []);
        AssertFailure(request, new DictionaryAiIdentityQueryResult(request.SchemaVersion, request.Stage,
            "uncertain", null, [], "insufficient_confidence"), "insufficient_confidence");
    }

    [Theory]
    [InlineData("insufficient_confidence", "no_supported_result")]
    [InlineData("not_found", "no_supported_result")]
    [InlineData("no_supported_result", "no_supported_result")]
    [InlineData("provider_refusal", "provider_refusal")]
    [InlineData("invalid_stage_input", "invalid_input")]
    [InlineData("invalid_input", "invalid_input")]
    [InlineData("provider_unavailable", "provider_unavailable")]
    [InlineData("untrusted arbitrary provider text", "provider_unavailable")]
    public void DurableQueryFailureUsesApprovedSafeSemanticCodes(string source, string expected)
    {
        var coordinatorReason = (string)typeof(DictionaryAiCoordinator).GetMethod("QueryReason",
            BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source])!;
        Assert.Equal(expected, coordinatorReason);
        var sanitize = typeof(EfDictionaryAiRuntimeStore).GetMethod("SafeQueryFailure", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(expected, (string)sanitize.Invoke(null, [coordinatorReason])!);
        Assert.Equal(expected, (string)sanitize.Invoke(null, [source])!);
    }

    [Fact]
    public void CoveragePromptExplainsImportedEnglishGlossesWithoutWaivingAbstention()
    {
        var prompts = typeof(OpenAiDictionaryProvider).Assembly.GetType("LexiLoop.Infrastructure.Dictionary.Ai.OpenAiDictionaryPrompts")!;
        var prompt = (string)prompts.GetMethod("For", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, ["sense_inventory", DictionaryAiIdentityContract.CoverageSchema])!;
        Assert.Contains("definitionLanguage en is a valid English gloss", prompt);
        Assert.Contains("usage/register/domain labels", prompt);
        Assert.Contains("return uncertain/insufficient_confidence with null data", prompt);
        Assert.Contains("Any correction proposal blocks the entire assessment", prompt);
    }

    private static object Failure(object result, string schema, string status, string reason)
    {
        var json = JsonSerializer.SerializeToNode(result, result.GetType(), Json)!.AsObject();
        json["schemaVersion"] = schema;
        json["status"] = status;
        json["data"] = null;
        json["correctionProposals"] = new JsonArray();
        json["reasonCode"] = reason;
        return json.Deserialize(result.GetType(), Json)!;
    }

    private static DictionaryAiStageWork Work(object request) => new(null!, null!, request, null);

    private static void AssertFailure(object request, object result, string expected) =>
        Assert.Equal(expected, Assert.Throws<DictionaryAiProviderException>(() =>
            DictionaryAiRuntimeValidation.Validate(Work(request), result)).ReasonCode);
}
