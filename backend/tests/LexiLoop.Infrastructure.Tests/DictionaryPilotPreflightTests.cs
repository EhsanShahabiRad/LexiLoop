using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryProviderTests;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryPilotPreflightTests
{
    [Theory]
    [InlineData("umfahren")]
    [InlineData("übersetzen")]
    public void Version_one_cannot_distinguish_same_spelling_same_POS_verb_homographs(string lemma)
    {
        var contract = new DictionaryAiQueryResolutionContract(new(256, 256, 16, 32768), ["de", "en"], ["verb"]);
        var request = new DictionaryAiQueryResolutionRequest(lemma, "de", "de", "en", "de-verb-v1", []);
        var candidate = new DictionaryAiQueryResolutionCandidate(lemma, "verb", "word", "headword", lemma);
        var result = new DictionaryAiQueryResolutionResult(
            DictionaryAiQueryResolutionContract.SchemaVersion, "query_resolution", "completed",
            new("word", [candidate, candidate]), [], null);

        var exception = Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, result));

        Assert.Equal("duplicate_candidate", exception.ReasonCode);
    }

    [Theory]
    [InlineData("lexicalVariant")]
    [InlineData("existingLexemeRef")]
    public void Version_one_does_not_accept_an_unapproved_identity_discriminator(string property)
    {
        var contract = new DictionaryAiQueryResolutionContract(new(256, 256, 16, 32768), ["de", "en"], ["verb"]);
        var request = new DictionaryAiQueryResolutionRequest("umfahren", "de", "de", "en", "de-verb-v1", []);
        var result = new DictionaryAiQueryResolutionResult(
            DictionaryAiQueryResolutionContract.SchemaVersion, "query_resolution", "completed",
            new("word", [new("umfahren", "verb", "word", "headword", "umfahren")]), [], null);
        var payload = JsonSerializer.SerializeToNode(result, JsonOptions)!;
        payload["data"]!["candidates"]![0]![property] = "separable_variant";

        var exception = Assert.Throws<DictionaryAiContractException>(
            () => contract.ReadResponse(request, payload.ToJsonString()));

        Assert.Equal("invalid_json", exception.ReasonCode);
    }

    [Theory]
    [InlineData("organization_spend_limit_exceeded", true)]
    [InlineData("organization_spend_limit_exceeded", false)]
    [InlineData("project_spend_limit_exceeded", true)]
    [InlineData("project_spend_limit_exceeded", false)]
    [InlineData("organization_usage_limit_exceeded", true)]
    [InlineData("organization_usage_limit_exceeded", false)]
    [InlineData("credit_balance_exhausted", true)]
    [InlineData("credit_balance_exhausted", false)]
    public async Task Documented_billing_limits_suspend_shared_dispatch_without_retry_or_new_scope_bypass(
        string code, bool countFails)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount == countFails
            ? Reply(JsonSerializer.Serialize(new { error = new { code } }), 429)
            : rig.DefaultReply(call));

        await Reject(countFails ? "token_count_unavailable" : "provider_unavailable",
            () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(countFails ? 1 : 2, rig.Calls.Count);
        if (countFails)
        {
            Assert.Empty(rig.Provider.Usage);
        }
        else
        {
            Assert.False(Assert.Single(rig.Provider.Usage).IsSettled);
        }

        using var nextScope = new OpenAiDictionaryTestRig(limiter: rig.Limiter);
        await Reject("provider_suspended", () => nextScope.Provider.ResolveAsync(nextScope.Fixture.QueryRequest!));
        Assert.Empty(nextScope.Calls);
        Assert.Equal(0, nextScope.CredentialReads);
    }
}
