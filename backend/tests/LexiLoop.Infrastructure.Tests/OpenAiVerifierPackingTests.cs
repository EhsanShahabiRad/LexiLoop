using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiVerifierPackingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackedContextPreservesEveryNonNullValueCandidateAndQualityBinding(bool focused)
    {
        using var rig = new OpenAiDictionaryTestRig();
        object request = focused ? TranslationDefinitionTests.Focus() : TranslationDefinitionTests.CoreRequest();
        object candidate = focused ? TranslationDefinitionTests.Details(TranslationDefinitionTests.Focus()) : LargeCore();
        var work = await rig.WorkAsync(request);
        var original = DictionaryAiCoreQualityContract.Create(work, candidate);
        var before = DictionaryAiCoreQualityContract.Payload(candidate);
        var packed = JsonNode.Parse(Pack(original))!.AsObject();
        Assert.Equal("candidate-text-refs-null-defaults-v1", packed["transportEncoding"]!.GetValue<string>());
        packed.Remove("transportEncoding");
        var expected = JsonSerializer.SerializeToNode(original, original.GetType(), OpenAiDictionaryTestRig.JsonOptions)!;
        var originalLength = expected.ToJsonString().Length;
        var texts = original.Candidates.ToDictionary(item => item.Reference, item => item.Text);
        var replacements = 0;
        Expand(packed["existingData"]);
        RemoveNulls(expected);
        Assert.True(JsonNode.DeepEquals(expected, packed));
        Assert.True(replacements > 0);
        Assert.Equal(before, DictionaryAiCoreQualityContract.Payload(candidate));
        Assert.Equal(original.Candidates.Count, packed["candidates"]!.AsArray().Count);

        DictionaryReferenceDefinitionTests.Respond(rig, candidate);
        var outcome = await rig.Provider.ExecuteLazyAsync(work, default);
        var returned = outcome is DictionaryAiAcceptedStage accepted ? accepted.Result : outcome;
        Assert.Equal(before, DictionaryAiCoreQualityContract.Payload(returned));
        var returnedDefinitions = focused
            ? Assert.IsType<DictionarySenseDetailsV3Result>(returned).TranslationDefinitions
            : Assert.IsType<DictionaryVerbCoreV3Result>(returned).TranslationDefinitions;
        Assert.Equal(original.Candidates.Count(item => item.Kind == "translation_definition"), returnedDefinitions.Count);
        Assert.All(returnedDefinitions, item => Assert.True(
            DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work, returned, item)));
        Assert.NotNull(work.CoreQualityApproval);
        var calls = rig.Calls.Where(call => call.IsQuality).Select(call => JsonNode.Parse(call.Body)!).ToArray();
        Assert.Equal(2, calls.Length);
        foreach (var field in new[] { "input", "instructions", "text", "model", "reasoning" })
            Assert.True(JsonNode.DeepEquals(calls[0][field], calls[1][field]), field);
        Assert.Equal(original.Candidates.Select(item => item.Reference),
            JsonNode.Parse(calls[0]["input"]!.GetValue<string>())!["candidates"]!.AsArray()
                .Select(item => item!["reference"]!.GetValue<string>()));
        Assert.Equal("lexiloop-openai-compact-translation-quality-prompt-v3", rig.Provider.Usage.Last().PromptVersion);
        Assert.Equal(4, rig.Calls.Count);
        if (!focused)
            Assert.True(Pack(original).Length < originalLength * .85, $"Packed {Pack(original).Length}; original {originalLength} characters.");

        void Expand(JsonNode? node)
        {
            if (node is JsonObject obj)
                foreach (var (name, value) in obj.ToArray())
                    if (value is JsonObject reference && reference.Count == 1 && reference["candidateText"] is { } key)
                    { obj[name] = texts[key.GetValue<string>()]; replacements++; }
                    else Expand(value);
            else if (node is JsonArray array)
                for (var index = 0; index < array.Count; index++)
                    if (array[index] is JsonObject reference && reference.Count == 1 && reference["candidateText"] is { } key)
                    { array[index] = texts[key.GetValue<string>()]; replacements++; }
                    else Expand(array[index]);
        }
    }

    private static string Pack(DictionaryAiCoreQualityRequest request) => (string)typeof(OpenAiDictionaryProvider).Assembly
        .GetType("LexiLoop.Infrastructure.Dictionary.Ai.OpenAiDictionaryQualityInput")!
        .GetMethod("Create", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
        .Invoke(null, [request])!;

    private static DictionaryVerbCoreV3Result LargeCore()
    {
        var seed = TranslationDefinitionTests.Core();
        var owner = seed.Data!.Candidates.Single();
        var senses = Enumerable.Range(1, 8).Select(index => owner.Senses[0] with
        {
            Reference = "sense_" + index,
            DefinitionText = "eine bestimmte Handlung ausführen, mit der ausgewählten Verwendung " + index,
            UsageNote = "The qualifier for this particular use " + index
        }).ToArray();
        var definitions = senses.SelectMany(sense => sense.Translations.Select(translation =>
            new DictionaryTranslationDefinitionAssessment(sense.Reference, translation.TranslationText, null,
                new("assessed", "en", "To express " + translation.TranslationText
                    + " in this particular German construction and with its stated participants " + sense.Reference + ".", null)))).ToArray();
        return seed with { Data = seed.Data with { Candidates = [owner with { Senses = senses }] }, TranslationDefinitions = definitions };
    }

    private static void RemoveNulls(JsonNode? node)
    {
        if (node is JsonObject obj)
            foreach (var (name, value) in obj.ToArray())
                if (value is null) obj.Remove(name); else RemoveNulls(value);
        else if (node is JsonArray array)
            foreach (var value in array) RemoveNulls(value);
    }
}
