using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryModelRoutingTests
{
    [Theory]
    [InlineData("mapping", "gpt-6-luna", "none", 0.000015)]
    [InlineData("core", "gpt-6.2-sol", "medium", 0.0003)]
    [InlineData("details", "gpt-6.2-sol", "medium", 0.0003)]
    public async Task CurrentGenerationAndVerifierUseTheirCountedProfiles(string kind, string model,
        string effort, double expectedCost)
    {
        using var rig = new OpenAiDictionaryTestRig();
        object request; object result;
        if (kind == "mapping")
        {
            request = new DictionaryVerbOwnerResolutionRequest("geht", "de", "de", "en", "de-verb-v1");
            result = new DictionaryVerbResolutionResult(DictionaryLazyContract.ResolutionSchema, "query_resolution", "completed",
                new("word", [new("owner_1", "gehen", "verb", "word", "simple", "inflected_form",
                    new("geht", "inflected", null, null, null, null))]), [], null);
        }
        else if (kind == "core") { request = TranslationDefinitionTests.CoreRequest(); result = TranslationDefinitionTests.Core(); }
        else { request = TranslationDefinitionTests.Focus(); result = TranslationDefinitionTests.Details((DictionarySenseDetailsV3Request)request); }
        var schema = kind == "mapping" ? DictionaryLazyContract.ResolutionSchema
            : kind == "core" ? DictionaryLazyContract.CoreV3Schema : DictionaryLazyContract.DetailsV3Schema;
        var scope = new DictionaryAiWorkScope(kind == "details" ? "lexical_relations" : "query_resolution",
            schema, "de-verb-v1", kind == "mapping" ? "geht" : kind == "core" ? "machen" : "gehen", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        DictionaryReferenceDefinitionTests.Respond(rig, result);
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.Equal(4, rig.Calls.Count);
        for (var index = 0; index < 4; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generation = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            Assert.Equal(index == 0 ? model : "gpt-6.2-sol", count["model"]!.GetValue<string>());
            Assert.Equal(index == 0 ? effort : "medium", count["reasoning"]!["effort"]!.GetValue<string>());
            foreach (var field in new[] { "model", "reasoning", "input", "instructions", "text" })
                Assert.True(JsonNode.DeepEquals(count[field], generation[field]), field);
        }
        Assert.Equal(model, rig.Provider.Usage[0].Model);
        Assert.Equal(Convert.ToDecimal(expectedCost), rig.Provider.Usage[0].SettledUsd);
        Assert.Equal("gpt-6.2-sol", rig.Provider.Usage[1].Model);
        Assert.Equal(0.0003m, rig.Provider.Usage[1].SettledUsd);
        Assert.NotNull(work.CoreQualityApproval);
    }

    [Fact]
    public async Task AResponseFromTheOtherAllowedModelCannotBeSettledOrTriggerFallback()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                DictionaryAiCoreQualityContract.Payload(TranslationDefinitionTests.Core()), model: "gpt-6-luna").ToJsonString()));
        var work = await rig.WorkAsync(TranslationDefinitionTests.CoreRequest());
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal("model_mismatch", error.ReasonCode);
        Assert.Equal(2, rig.Calls.Count);
        var usage = Assert.Single(rig.Provider.Usage);
        Assert.Equal("gpt-6.2-sol", usage.Model);
        Assert.False(usage.IsSettled);
        Assert.Null(usage.SettledUsd);
    }

    [Fact]
    public void MixedModelReservationsRetainTheirOwnPricesAndReasoningIsNotDoubleBilled()
    {
        using var budget = new OpenAiDictionaryRunBudget(1m);
        var luna = budget.Reserve(100, 100, "gpt-6-luna");
        var sol = budget.Reserve(100, 100, "gpt-6.2-sol");
        Assert.Equal(0.000075m, luna.ReservedUsd);
        Assert.Equal(0.0015m, sol.ReservedUsd);
        budget.Settle(luna, 100, 10, 0);
        budget.Settle(sol, 100, 10, 8);
        Assert.Equal(0.000315m, budget.Current.SettledUsd);
        Assert.Equal(budget.Current.SettledUsd, budget.Current.AccountedUsd);
        Assert.Equal(0, budget.Current.PendingReservations);
        Assert.Throws<DictionaryAiProviderException>(() => budget.Reserve(100, 100, "unapproved-model"));
    }

    [Fact]
    public async Task GeneratedSourceKeepsTheActualContentModelAndRoutingProvenance()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new LexiLoopDbContext(options);
        using var rig = new OpenAiDictionaryTestRig();
        var work = await rig.WorkAsync(TranslationDefinitionTests.CoreRequest());
        var method = typeof(EfDictionaryAiRuntimeStore).GetMethod("SourceAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var source = await (Task<DictionarySource>)method.Invoke(new EfDictionaryAiRuntimeStore(
            options,
            new LexiLoop.Infrastructure.Services.SystemDateTimeProvider()), [db, work, CancellationToken.None])!;
        Assert.Contains("gpt-6.2-sol", source.Version);
        var attribution = JsonNode.Parse(source.Attribution!)!;
        Assert.Equal("gpt-6.2-sol", attribution["model"]!.GetValue<string>());
        Assert.Equal("medium", attribution["reasoningEffort"]!.GetValue<string>());
        Assert.Equal("openai-verb-model-routing-v1", attribution["modelRoutingVersion"]!.GetValue<string>());
    }
}
