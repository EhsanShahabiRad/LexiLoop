using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoreAtomicFormTests
{
    [Theory]
    [InlineData(DictionaryLazyContract.CoreSchema)]
    [InlineData(DictionaryLazyContract.CoreV2Schema)]
    [InlineData(DictionaryLazyContract.CoreV3Schema)]
    public async Task CoreProducerAllowsSeparateKannAnalysesAndRejectsInvalidSlotCombinations(string version)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var core = new DictionaryVerbCoreV3Request("kann", "de", "de", "en", "de-verb-v1", "page_2", 2,
            [new("lexeme_1", "können", "simple", [])], []);
        object request = version == DictionaryLazyContract.CoreV3Schema ? core
            : version == DictionaryLazyContract.CoreV2Schema ? core.ToV2() : core.ToV2().ToLegacy();
        var translated = Result();
        object result = version == DictionaryLazyContract.CoreV3Schema ? translated
            : version == DictionaryLazyContract.CoreV2Schema ? translated.ToV2() : translated.ToV2().ToLegacy();
        DictionaryReferenceDefinitionTests.Respond(rig, result);
        var work = await rig.WorkAsync(request);
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.NotNull(work.CoreQualityApproval);
        Assert.Equal(4, rig.Calls.Count);
        foreach (var call in rig.Calls.Where(c => !c.IsQuality))
        {
            var body = JsonNode.Parse(call.Body)!;
            var schema = body["text"]!["format"]!["schema"]!;
            var data = Field(schema, schema, "data");
            var candidate = Field(schema, data, "candidates")["items"]!;
            var form = Field(schema, candidate, "matchedForm");
            foreach (var person in new[] { "first", "third" })
                Assert.True(Accepts(schema, form, JsonSerializer.SerializeToNode(
                    new DictionaryAiAtomicForm("kann", "finite", "indicative", "present", person, "singular"), OpenAiDictionaryTestRig.JsonOptions)));
            foreach (var invalid in new[]
            {
                new DictionaryAiAtomicForm("kann", "finite", "indicative", "present", "first_or_third", "singular"),
                new DictionaryAiAtomicForm("kann", "finite", "indicative", "present", null, "singular"),
                new DictionaryAiAtomicForm("kann", "finite", null, "present", "third", "singular"),
                new DictionaryAiAtomicForm("kann", "finite", "subjunctive_ii", "present", "third", "singular"),
                new DictionaryAiAtomicForm("kann", "finite", "indicative", "present", "formal", null),
                new DictionaryAiAtomicForm("kann", "finite", "imperative", "present", "third", "singular")
            })
            {
                Assert.False(Accepts(schema, form, JsonSerializer.SerializeToNode(invalid, OpenAiDictionaryTestRig.JsonOptions)));
                Assert.Equal("grammar_atomic_slot", Assert.Throws<DictionaryAiContractException>(() =>
                    new DictionaryAiGrammarContract(new(1024, 1, 1, 32, 1, 1, 1, 1, DictionaryLazyContract.MaximumBytes), ["de", "en"], ["verb"])
                        .ValidateReviewedForm(invalid)).ValidationRule);
            }
            Assert.True(Accepts(schema, form, null));
            var prompt = body["instructions"]!.GetValue<string>();
            Assert.Contains("ONE complete grammatical analysis", prompt);
            Assert.Contains("first/second/third/formal", prompt);
            Assert.Contains("independent resolution", prompt);
            Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
        }
    }

    [Fact]
    public async Task CoreProducerSlotUnionMatchesTheRuntimeGrammarContract()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = new DictionaryVerbCoreV3Request("kann", "de", "de", "en", "de-verb-v1", "page_2", 2,
            [new("lexeme_1", "können", "simple", [])], []);
        DictionaryReferenceDefinitionTests.Respond(rig, Result());
        await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(request), default);
        var body = JsonNode.Parse(rig.Calls.First(c => !c.IsQuality).Body)!;
        var schema = body["text"]!["format"]!["schema"]!;
        var form = Field(schema, Field(schema, Field(schema, schema, "data"), "candidates")["items"]!, "matchedForm");
        foreach (var mood in new string?[] { null, "indicative", "subjunctive_i", "subjunctive_ii", "imperative", "unsupported" })
        foreach (var tense in new string?[] { null, "present", "preterite", "perfect", "pluperfect", "future_i", "future_ii", "wuerde_present", "wuerde_perfect" })
        foreach (var person in new string?[] { null, "first", "second", "third", "formal", "first_or_third" })
        foreach (var number in new string?[] { null, "singular", "plural" })
        {
            var expected = mood is null && tense is null && person is null && number is null
                || DictionaryAiGrammarContract.IsSupportedSlot(mood, tense, person, number);
            var value = JsonSerializer.SerializeToNode(new DictionaryAiAtomicForm("kann", "finite", mood, tense, person, number), OpenAiDictionaryTestRig.JsonOptions);
            Assert.Equal(expected, Accepts(schema, form, value));
        }
    }

    internal static DictionaryVerbCoreV3Result Result(string text = "kann", string person = "first") =>
        new(DictionaryLazyContract.CoreV3Schema, "query_resolution", "completed", new("word",
            [new("new_owner_1", "lexeme_1", "können", "verb", "word", "simple", "inflected_form",
                new(text, "finite", "indicative", "present", person, "singular"),
                [new("new_sense_1", null, "die Fähigkeit zu etwas haben", null, null, null,
                    [new("can", null, null, null)], new("uncertain", "en", null, "missing_context"))])], "exhausted"), [], null,
            [new("new_sense_1", "can", null, new("assessed", "en", "To have the ability to do something.", null))]);

    private static JsonNode Resolve(JsonNode schema, JsonNode node)
    {
        if (node["$ref"] is { } reference) return Resolve(schema, schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!);
        if (node["anyOf"] is JsonArray choices) return Resolve(schema, choices.First(c => c?["type"]?.GetValue<string>() != "null")!);
        return node;
    }

    private static JsonNode Field(JsonNode schema, JsonNode node, string key) => Resolve(schema, node)["properties"]![key]!;

    private static bool Accepts(JsonNode schema, JsonNode rule, JsonNode? value)
    {
        if (rule["$ref"] is { } reference) return Accepts(schema, schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!, value);
        if (rule["anyOf"] is JsonArray choices) return choices.Any(c => Accepts(schema, c!, value));
        var type = rule["type"]?.GetValue<string>();
        if (value is null) return type == "null";
        if (type == "null") return false;
        if (rule["enum"] is JsonArray allowed && !allowed.Any(c => JsonNode.DeepEquals(c, value))) return false;
        if (type == "object")
        {
            if (value is not JsonObject fields) return false;
            var properties = rule["properties"]!.AsObject();
            return rule["required"]!.AsArray().All(k => fields.ContainsKey(k!.GetValue<string>()))
                && fields.All(p => properties[p.Key] is { } child && Accepts(schema, child, p.Value));
        }
        return type == "string" && value.GetValueKind() == JsonValueKind.String;
    }
}
