using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCompactCoreRegressionTests
{
    private static DictionaryVerbCoreRequest Request() => new("unterrichte", "de", "de", "en", "de-verb-v1",
        "page_2", 2, [new("lexeme_1", "unterrichten", "simple", [])]);

    private static DictionaryVerbCoreResult Result() => new(DictionaryLazyContract.CoreSchema, "query_resolution", "completed",
        new("word", [new("new_candidate_1", "lexeme_1", "unterrichten", "verb", "word", "simple", "inflected_form",
            new("unterrichte", "finite", "indicative", "present", "first", "singular"),
            [new("new_sense_1", null, "einer Person Kenntnisse oder Fertigkeiten vermitteln", null, null, null,
                [new("to teach", null, null, null), new("to instruct", null, null, null)])])], "exhausted"), [], null);

    [Theory]
    [InlineData("empty_senses")]
    [InlineData("empty_translations")]
    [InlineData("reused_owner_reference")]
    public void IdentityOnlyOrCollidingCoreResponseRemainsRejected(string defect)
    {
        var result = Result(); var candidate = result.Data!.Candidates[0];
        candidate = defect switch
        {
            "empty_senses" => candidate with { Senses = [] },
            "empty_translations" => candidate with { Senses = [candidate.Senses[0] with { Translations = [] }] },
            _ => candidate with { Reference = "lexeme_1" }
        };
        Assert.Throws<DictionaryAiContractException>(() => DictionaryLazyContract.ValidateResult(Request(),
            result with { Data = result.Data with { Candidates = [candidate] } }));
    }

    [Fact]
    public async Task EmptyCanonicalOwnerGetsCoreContentAndIndependentVerificationUnderStrictWireBounds()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = Request(); var result = Result();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        var scope = new DictionaryAiWorkScope("query_resolution", DictionaryLazyContract.CoreSchema, "de-verb-v1",
            request.QueryText, "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        var accepted = Assert.IsType<DictionaryVerbCoreResult>(await rig.Provider.ExecuteLazyAsync(work, default));
        Assert.NotEmpty(accepted.Data!.Candidates[0].Senses);
        Assert.NotNull(work.CoreQualityApproval);
        Assert.Equal(4, rig.Calls.Count);
        Assert.Equal(2, rig.Calls.Count(c => c.IsQuality));
        foreach (var call in rig.Calls.Where(c => !c.IsQuality))
        {
            var body = JsonNode.Parse(call.Body)!;
            var schema = body["text"]!["format"]!["schema"]!;
            JsonNode Resolve(JsonNode node)
            {
                while (true)
                {
                    if (node["$ref"] is { } reference) { node = schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!; continue; }
                    if (node["anyOf"] is JsonArray alternatives) { node = alternatives.First(n => n?["type"]?.GetValue<string>() != "null")!; continue; }
                    return node;
                }
            }
            var data = Resolve(schema["properties"]!["data"]!);
            var candidates = data["properties"]!["candidates"]!;
            Assert.Equal(0, candidates["minItems"]!.GetValue<int>());
            var owner = Resolve(candidates["items"]!);
            var senses = owner["properties"]!["senses"]!;
            Assert.Equal(1, senses["minItems"]!.GetValue<int>());
            Assert.Equal(8, senses["maxItems"]!.GetValue<int>());
            var sense = Resolve(senses["items"]!);
            var translations = sense["properties"]!["translations"]!;
            Assert.Equal(1, translations["minItems"]!.GetValue<int>());
            Assert.Equal(4, translations["maxItems"]!.GetValue<int>());
            var prompt = body["instructions"]!.GetValue<string>();
            Assert.Contains("NOT an identity-only", prompt);
            Assert.Contains("has no stored meanings yet", prompt);
            Assert.Contains("candidate.reference must NOT equal existingLexemeRef", prompt);
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task CorrectedPromptContextDoesNotReusePriorInvalidCandidateCooldown()
    {
        await using var fixture = await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        var clock = new SystemDateTimeProvider(); var allocation = new DevelopmentDictionaryAi();
        var store = new EfDictionaryAiRuntimeStore(fixture.Options, clock, queryPolicy: new(true, false),
            queryAllocation: allocation, queryUser: new FakeCurrentUserService());
        await using var db = fixture.Open();
        var request = new DictionaryResolutionRequest("unterrichte", "de", "de", "en");
        var context = (string)await (Task<string>)typeof(EfDictionaryAiRuntimeStore)
            .GetMethod("QueryContextAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(store, [db, request, CancellationToken.None])!;
        var old = JsonNode.Parse(context)!;
        Assert.Equal(OpenAiDictionaryPolicy.CorePromptVersion, old["query"]!["corePromptVersion"]!.GetValue<string>());
        old["query"]!.AsObject().Remove("corePromptVersion");
        var de = await db.Languages.SingleAsync(l => l.Code == "de");
        var en = await db.Languages.SingleAsync(l => l.Code == "en");
        var root = new DictionaryQueryOperation("unterrichte", de.Id, de.Id, en.Id, allocation.AllocationId,
            old.ToJsonString(), clock.UtcNow, clock.UtcNow);
        root.Close(clock.UtcNow, "invalid_candidate"); db.Add(root); await db.SaveChangesAsync();
        var result = await store.StartAsync(request, clock.UtcNow, default);
        Assert.Equal("not_admitted", result.Admission);
        Assert.Equal("provider_suspended", result.ReasonCode);
        Assert.NotEqual("reused", result.Admission);
        Assert.Equal("invalid_candidate", (await db.DictionaryQueryOperations.SingleAsync()).LastFailureCode);
    }
}
