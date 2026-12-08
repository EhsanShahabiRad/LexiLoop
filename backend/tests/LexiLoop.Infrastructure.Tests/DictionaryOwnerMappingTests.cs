using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryOwnerMappingTests
{
    private static async Task<DictionaryAiStageWork> WorkAsync(OpenAiDictionaryTestRig rig, DictionaryVerbOwnerResolutionRequest request)
    {
        var scope = new DictionaryAiWorkScope("query_resolution", request.SchemaVersion, "de-verb-v1", request.QueryText, "de", "de", "en", null);
        return new(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
    }
    private static DictionaryVerbOwnerResolutionRequest Request() => new("gehe", "de", "de", "en", "de-verb-v1");
    private static DictionaryVerbResolutionResult Result(bool extra = false, string query = "gehe", string lemma = "gehen")
    {
        var first = new DictionaryVerbResolutionCandidate("owner_1", lemma, "verb", "word", "simple", "inflected_form",
            new(query, "inflected", null, null, null, null));
        return new(DictionaryLazyContract.ResolutionSchema, "query_resolution", "completed",
            new("word", extra ? [first, first with { Reference = "owner_2", Lemma = "stehen" }] : [first]), [], null);
    }

    [Theory]
    [InlineData("gehe", "gehen")]
    [InlineData("ruft an", "anrufen")]
    [InlineData("freut sich", "freuen")]
    public async Task MappingProducerAndVerifierDoNotRequireConjugation(string query, string lemma)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var candidateResult = Result(query: query, lemma: lemma);
        DictionaryReferenceDefinitionTests.Respond(rig, candidateResult);
        var work = await WorkAsync(rig, new(query, "de", "de", "en", "de-verb-v1"));
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.NotNull(work.CoreQualityApproval);
        Assert.IsType<DictionaryAiOwnerMappingQualityRequest>(DictionaryAiCoreQualityContract.Create(work, candidateResult));
        Assert.Equal(4, rig.Calls.Count);
        foreach (var call in rig.Calls.Where(c => !c.IsQuality))
        {
            var body = JsonNode.Parse(call.Body)!;
            Assert.Contains("ONE candidate per distinct owner", body["instructions"]!.GetValue<string>());
            Assert.DoesNotContain("existingData", body["input"]!.GetValue<string>());
            var schema = body["text"]!["format"]!["schema"]!;
            var candidate = Field(schema, Field(schema, schema, "data"), "candidates")["items"]!;
            var reference = Resolve(schema, Field(schema, candidate, "reference"));
            Assert.Equal(DictionaryLazyContract.ResolutionReferencePattern, reference["pattern"]!.GetValue<string>());
            Assert.Equal(1, reference["minLength"]!.GetValue<int>());
            Assert.Equal(64, reference["maxLength"]!.GetValue<int>());
            Assert.Contains("No dots or hyphens", body["instructions"]!.GetValue<string>());
            var form = Resolve(schema, Field(schema, candidate, "matchedForm"));
            Assert.Equal("inflected", Resolve(schema, Field(schema, form, "formType"))["enum"]![0]!.GetValue<string>());
            foreach (var key in new[] { "mood", "tense", "person", "number" })
                Assert.Equal("null", Field(schema, form, key)["type"]!.GetValue<string>());
        }
        Assert.All(rig.Calls.Where(c => c.IsQuality), c => Assert.Contains("mapping-only owner policy", c.Body));
        Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
    }

    [Theory]
    [InlineData("verb-1")]
    [InlineData("verb.1")]
    [InlineData("_verb")]
    [InlineData("1verb")]
    [InlineData("verb_1\n")]
    public void CurrentMappingReferencesMustFitTheOperationalStorageContract(string reference)
    {
        var result=Result();
        result=result with{Data=result.Data! with{Candidates=[result.Data.Candidates[0] with{Reference=reference}]}};
        var error=Assert.Throws<DictionaryAiContractException>(()=>DictionaryLazyContract.ValidateResult(Request(),result));
        Assert.Equal("resolution_reference",error.ValidationRule);
    }

    [Theory]
    [InlineData("v")]
    [InlineData("verb_1")]
    [InlineData("verb_01_A")]
    public void SafeReferencesRemainValidForBothTheMappingAndOperationalCandidate(string reference)
    {
        foreach(var value in new[]{reference,"v"+new string('a',63)})
        {
            var result=Result();
            result=result with{Data=result.Data! with{Candidates=[result.Data.Candidates[0] with{Reference=value}]}};
            DictionaryLazyContract.ValidateResult(Request(),result);
            _=new LexiLoop.Domain.Models.Dictionary.DictionaryQueryCandidate(Guid.NewGuid(),Guid.NewGuid(),1,value,
                "gehen","verb",LexiLoop.Domain.Models.Dictionary.LexicalEntryKind.Word,
                DictionaryAiLexicalIdentity.Profile,"simple",DateTime.UtcNow);
        }
    }

    [Fact]
    public async Task LemmaCoreProducerCannotGenerateAnotherFormOrUnboundOwner()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = new DictionaryVerbCoreV3Request("können", "de", "de", "en", "de-verb-v1", "page_2", 2,
            [new("lexeme_1", "können", "simple", [])], []);
        var original = DictionaryCoreAtomicFormTests.Result();
        var result = original with { Data = original.Data! with { Candidates = [original.Data!.Candidates[0] with { MatchType = "headword", MatchedForm = null }] } };
        DictionaryReferenceDefinitionTests.Respond(rig, result);
        await rig.Provider.ExecuteLazyAsync(await rig.WorkAsync(request), default);
        foreach (var call in rig.Calls.Where(c => !c.IsQuality))
        {
            var schema = JsonNode.Parse(call.Body)!["text"]!["format"]!["schema"]!;
            var candidate = Field(schema, Field(schema, schema, "data"), "candidates")["items"]!;
            Assert.Equal("headword", Resolve(schema, Field(schema, candidate, "matchType"))["enum"]![0]!.GetValue<string>());
            Assert.Equal("null", Field(schema, candidate, "matchedForm")["type"]!.GetValue<string>());
            Assert.Equal("string", Field(schema, candidate, "existingLexemeRef")["type"]!.GetValue<string>());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PartialProofPreservesFullEvidenceAndSelectsOnlyPassingMappings(bool allRejected)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = Result(extra: true);
        DictionaryReferenceDefinitionTests.Respond(rig, original);
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var request = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(), OpenAiDictionaryTestRig.JsonOptions)!;
            var result = new DictionaryAiCoreQualityResult(request.SchemaVersion, request.Stage, "completed",
                new(request.Candidates.Select(c => new DictionaryAiCoreQualityAssessment(c.Reference,
                    allRejected || c.Reference == "owner_2" ? "reject" : "pass",
                    allRejected || c.Reference == "owner_2" ? ["unsupported_meaning"] : [],
                    allRejected || c.Reference == "owner_2" ? "Synthetic rejected mapping." : null)).ToArray()), [], null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        };
        var work = await WorkAsync(rig, Request());
        if (allRejected)
        {
            Assert.Equal("no_supported_result", (await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default))).ReasonCode);
            Assert.Null(work.CoreQualityApproval);
        }
        else
        {
            await rig.Provider.ExecuteLazyAsync(work, default);
            var selected = DictionaryAiCoreQualityContract.ApprovedOwnerMappings(work, original);
            Assert.Equal("owner_1", Assert.Single(selected.Data!.Candidates).Reference);
            Assert.Equal(2, original.Data!.Candidates.Count);
            Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(work, selected));
            var legacy = work with { Request = new DictionaryVerbResolutionRequest("gehe", "de", "de", "en", "de-verb-v1") };
            Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(legacy, original));
        }
        Assert.Equal(4, rig.Calls.Count);
        Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
    }

    private static JsonNode Resolve(JsonNode schema, JsonNode node)
    {
        if (node["$ref"] is { } reference) return Resolve(schema, schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!);
        if (node["anyOf"] is JsonArray choices) return Resolve(schema, choices.First(c => c?["type"]?.GetValue<string>() != "null")!);
        return node;
    }
    private static JsonNode Field(JsonNode schema, JsonNode node, string key) => Resolve(schema, node)["properties"]![key]!;
}
