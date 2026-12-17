using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiFocusedGrammarAndDetailsTests
{
    internal static DictionaryVerbGrammarSectionRequest Grammar(DictionaryGrammarSelector? selector = null) =>
        new("haben", "de", "de", "en", "de-verb-v1", "simple", selector ?? new("sense_valency"),
            new(new("lexeme_2", "haben", "verb", "word", selector is null || selector.Section == "sense_valency"
                ? [new("sense_7", "etwas besitzen", "de", null, null, null)] : []), [], []));

    internal static DictionaryVerbGrammarSectionResult Valency(string senseRef = "sense_7") =>
        new(DictionaryLazyContract.GrammarSchema, "grammar_morphology", "completed", new([], [], [],
            new([], [], [], [new(senseRef, "known", "transitive", ["haben"],
                [new("object", "required", "accusative", null, null)], null)])), [], null);

    private static DictionaryVerbGrammarSectionResult Future() =>
        Valency() with { Data = new([], [], [], new([], [],
            [new("indicative", "future_i", "first", "singular", "known", ["werde haben"], null)], [])) };

    private static void ReplyWith(OpenAiDictionaryTestRig rig, object response) =>
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                System.Text.Json.JsonSerializer.Serialize(response, response.GetType(), OpenAiDictionaryTestRig.JsonOptions)).ToJsonString()));

    private static JsonNode Resolve(JsonNode schema, JsonNode node)
    {
        if (node["$ref"] is { } reference) return Resolve(schema, schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!);
        if (node["anyOf"] is JsonArray alternatives)
            return Resolve(schema, alternatives.First(n => n?["type"]?.GetValue<string>() != "null")!);
        return node;
    }
    private static JsonNode Field(JsonNode schema, JsonNode node, string key) => Resolve(schema, node)["properties"]![key]!;
    private static string[] Choices(JsonNode schema, JsonNode node) => Resolve(schema, node)["enum"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray();

    [Fact]
    public async Task ValencyProducerUsesOnlyTheSelectedSenseAndExactContractVocabulary()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = Grammar(); ReplyWith(rig, Valency());
        var outcome = Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(request), default));
        Assert.Equal("sense_7", Assert.Single(((DictionaryVerbGrammarSectionResult)outcome.Result).Data!.Additions.SenseValency).SenseRef);
        Assert.Equal(2, rig.Calls.Count); Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
        foreach (var call in rig.Calls)
        {
            var body = JsonNode.Parse(call.Body)!; var schema = body["text"]!["format"]!["schema"]!;
            Assert.Equal("gpt-6.2-sol", body["model"]!.GetValue<string>());
            Assert.Equal("medium", body["reasoning"]!["effort"]!.GetValue<string>());
            var data = Field(schema, schema, "data"); var additions = Field(schema, data, "additions");
            var valency = Field(schema, additions, "senseValency")["items"]!;
            Assert.Equal(new[] { "sense_7" }, Choices(schema, Field(schema, valency, "senseRef")));
            Assert.Equal(new[] { "intransitive", "transitive", "ditransitive", "ambitransitive", "impersonal", "copular" },
                Choices(schema, Field(schema, valency, "transitivity")));
            Assert.Equal(new[] { "haben", "sein" }, Choices(schema, Field(schema, valency, "auxiliaries")["items"]!));
            foreach (var key in new[] { "classification", "principalParts", "activeParadigms" })
                Assert.Equal(0, Field(schema, additions, key)["maxItems"]!.GetValue<int>());
            Assert.Equal(0, Field(schema, data, "atomicForms")["maxItems"]!.GetValue<int>());
            Assert.Equal(0, Field(schema, data, "acceptedFormRefs")["maxItems"]!.GetValue<int>());
            Assert.Contains("prepositional_object", body["instructions"]!.GetValue<string>());
        }
    }

    [Theory]
    [InlineData("unknown", null)]
    [InlineData("not_applicable", "No applicable valency assessment.")]
    public void UnassessedValencyStaysUnassessedWithoutInventedContent(string status, string? note)
    {
        var result = Valency(); var item = result.Data!.Additions.SenseValency[0];
        DictionaryLazyContract.ValidateResult(Grammar(), result with { Data = result.Data with
        { Additions = result.Data.Additions with { SenseValency = [item with
            { AssessmentStatus = status, Transitivity = null, Auxiliaries = [], Complements = [], Note = note }] } } });
    }

    [Theory]
    [InlineData("reference", "grammar_valency_sense_ref")]
    [InlineData("assessment", "grammar_valency_assessment")]
    [InlineData("auxiliary", "grammar_valency_auxiliaries")]
    [InlineData("transitivity", "grammar_valency_transitivity")]
    [InlineData("complement", "grammar_complement_shape")]
    [InlineData("duplicate", "grammar_complement_duplicate")]
    [InlineData("unknown_content", "grammar_valency_unassessed_content")]
    public async Task InvalidValencyKeepsRejectingWithASafeSpecificDiagnostic(string defect, string rule)
    {
        var logger = new CaptureLogger(); using var rig = new OpenAiDictionaryTestRig(logger: logger);
        var result = Valency(); var item = result.Data!.Additions.SenseValency[0];
        item = defect switch
        {
            "reference" => item with { SenseRef = "private_foreign_ref" },
            "assessment" => item with { AssessmentStatus = "assessed" },
            "auxiliary" => item with { Auxiliaries = ["private_auxiliary"] },
            "transitivity" => item with { Transitivity = "private_transitivity" },
            "complement" => item with { Complements = [new("object", "required", "nominative", null, null)] },
            "duplicate" => item with { Complements = [item.Complements[0], item.Complements[0]] },
            _ => item with { AssessmentStatus = "unknown" }
        };
        ReplyWith(rig, result with { Data = result.Data with { Additions = result.Data.Additions with { SenseValency = [item] } } });
        var work = await rig.WorkAsync(Grammar());
        var error = await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal("invalid_valency", error.ReasonCode); Assert.Equal(rule, error.ValidationRule);
        var log = Assert.Single(logger.Events); Assert.Contains("ValidationRule=" + rule, log);
        Assert.DoesNotContain("private_", log); Assert.DoesNotContain("synthetic-test-credential", log);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Fact]
    public async Task FutureIAllowsTheAnalyticPhraseInTheProfileAndNoAtomicForm()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = Grammar(new("active_slot", "indicative", "future_i", "first", "singular"));
        ReplyWith(rig, Future());
        var outcome = Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(request), default));
        var result = (DictionaryVerbGrammarSectionResult)outcome.Result;
        Assert.Equal("werde haben", Assert.Single(Assert.Single(result.Data!.Additions.ActiveParadigms).Forms)); Assert.Empty(result.Data.AtomicForms);
        foreach (var call in rig.Calls)
        {
            var body = JsonNode.Parse(call.Body)!; var schema = body["text"]!["format"]!["schema"]!;
            var data = Field(schema, schema, "data"); var additions = Field(schema, data, "additions");
            var slot = Field(schema, additions, "activeParadigms")["items"]!;
            Assert.Equal(0, Field(schema, data, "atomicForms")["maxItems"]!.GetValue<int>());
            Assert.Equal(new[] { "future_i" }, Choices(schema, Field(schema, slot, "tense")));
            Assert.Equal(new[] { "first" }, Choices(schema, Field(schema, slot, "person")));
            Assert.Contains("multiword", body["instructions"]!.GetValue<string>());
        }
    }

    [Theory]
    [InlineData("werde haben", "first", "grammar_atomic_whitespace")]
    [InlineData("habe", "1sg", "grammar_atomic_slot")]
    public void InvalidAtomicFormsKeepRejecting(string text, string person, string rule)
    {
        var request = Grammar(new("active_slot", "indicative", "present", "first", "singular"));
        var result = Valency() with { Data = new([], [], [new(text, "finite", "indicative", "present", person, "singular")], new([], [], [], [])) };
        Assert.Equal(rule, Assert.Throws<DictionaryAiContractException>(() => DictionaryLazyContract.ValidateResult(request, result)).ValidationRule);
    }

    [Fact]
    public async Task DetailsProducerBindsTheExactSenseAndTranslationReferences()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = DictionaryLazyContractTests.Details(); ReplyWith(rig, DictionaryLazyContractTests.DetailsResult());
        Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(request), default));
        foreach (var call in rig.Calls)
        {
            var schema = JsonNode.Parse(call.Body)!["text"]!["format"]!["schema"]!; var data = Field(schema, schema, "data");
            Assert.Equal(new[] { "assessed", "uncertain" }, Choices(schema, Field(schema, data, "usageAssessment")));
            var notes = Field(schema, data, "translationNotes"); Assert.Equal(1, notes["minItems"]!.GetValue<int>()); Assert.Equal(1, notes["maxItems"]!.GetValue<int>());
            Assert.Equal(new[] { "translation_1" }, Choices(schema, Field(schema, notes["items"]!, "translationRef")));
            var relations = Field(schema, data, "relations"); Assert.Equal(2, relations["minItems"]!.GetValue<int>());
            Assert.Equal(new[] { "sense_1" }, Choices(schema, Field(schema, relations["items"]!, "senseRef")));
            Assert.Equal(0, Field(schema, relations["items"]!, "acceptedRelationRefs")["maxItems"]!.GetValue<int>());
        }
    }

    [Theory]
    [InlineData("usage", "details_usage_assessment")]
    [InlineData("missing", "details_translation_count")]
    [InlineData("reference", "details_translation_ref")]
    [InlineData("assessment", "details_translation_assessment")]
    [InlineData("relation", "details_relation_contract")]
    public async Task InvalidDetailsKeepRejectingWithBoundedDiagnostics(string defect, string rule)
    {
        var logger = new CaptureLogger(); using var rig = new OpenAiDictionaryTestRig(logger: logger);
        var response = DictionaryLazyContractTests.DetailsResult(); var data = response.Data!;
        data = defect switch
        {
            "usage" => data with { UsageAssessment = "known" },
            "missing" => data with { TranslationNotes = [] },
            "reference" => data with { TranslationNotes = [data.TranslationNotes[0] with { TranslationRef = "private_foreign_ref" }] },
            "assessment" => data with { TranslationNotes = [data.TranslationNotes[0] with { AssessmentStatus = "known" }] },
            _ => data with { Relations = [data.Relations[0] with { SenseRef = "private_foreign_ref" }, data.Relations[1]] }
        };
        ReplyWith(rig, response with { Data = data }); var work = await rig.WorkAsync(DictionaryLazyContractTests.Details());
        var error = await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal(rule, error.ValidationRule); Assert.Contains("ValidationRule=" + rule, Assert.Single(logger.Events));
        Assert.DoesNotContain("private_", logger.Events[0]); Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData(false, "grammar_envelope_or_json")]
    [InlineData(true, "details_envelope_or_json")]
    public async Task InvalidJsonUsesASafeStageSpecificFallback(bool details, string rule)
    {
        var logger = new CaptureLogger(); using var rig = new OpenAiDictionaryTestRig(logger: logger);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope("private-malformed-json").ToJsonString()));
        var work = await rig.WorkAsync(details ? DictionaryLazyContractTests.Details() : Grammar());
        await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Contains("ValidationRule=" + rule, Assert.Single(logger.Events)); Assert.DoesNotContain("private-", logger.Events[0]);
    }

    private sealed class CaptureLogger : ILogger<LexiLoop.Infrastructure.Dictionary.Ai.OpenAiDictionaryProvider>
    {
        internal readonly List<string> Events = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Events.Add(formatter(state, exception));
    }
}
