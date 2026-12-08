using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCompactBundleQualityTests
{
    internal static DictionaryVerbCoreRequest Request() => new("machen", "de", "de", "en", "de-verb-v1",
        "page_2", 2, [new("lexeme_1", "machen", "simple", [])]);

    internal static DictionaryVerbCoreResult Candidate(string? ownerRef = "lexeme_1") => new(DictionaryLazyContract.CoreSchema,
        "query_resolution", "completed", new("word", [new("owner_new", ownerRef, "machen", "verb", "word", "simple", "headword", null,
        [new("sense_make", null, "etwas herstellen", null, null, null,
            [new("make", null, null, null), new("create", null, null, null)]),
         new("sense_do", null, "eine Handlung ausführen", null, null, null, [new("do", null, null, null)]),
         new("sense_cause", null, "etwas bewirken", null, null, null, [new("make", null, null, null), new("cause", null, null, null)]),
         new("sense_work", null, "eine Tätigkeit ausüben", null, null, null, [new("work", null, null, null)])])], "exhausted"), [], null);

    internal static void Respond(OpenAiDictionaryTestRig rig, DictionaryVerbCoreResult candidate,
        Func<DictionaryAiCoreQualityItem, string> verdict)
    {
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var request = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(
                JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(), OpenAiDictionaryTestRig.JsonOptions)!;
            var result = new DictionaryAiCoreQualityResult(request.SchemaVersion, request.Stage, "completed",
                new(request.Candidates.Select(item =>
                {
                    var value = verdict(item);
                    return new DictionaryAiCoreQualityAssessment(item.Reference, value,
                        value == "pass" ? [] : ["unsupported_meaning"], value == "pass" ? null : "Synthetic independent assessment.");
                }).ToArray()), [], null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        };
    }

    [Theory]
    [InlineData("sense", "review")]
    [InlineData("translation", "reject")]
    [InlineData("translation", "uncertain")]
    public async Task OneNonpassItemHoldsItsWholeBundleWhileProofKeepsTheOriginal(string kind, string verdict)
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = Request(); var original = Candidate();
        Respond(rig, original, item => kind == "sense" ? item.Reference == "sense_work" ? verdict : "pass"
            : item.Text == "work" ? verdict : "pass");
        var work = await rig.WorkAsync(request);
        var result = Assert.IsType<DictionaryVerbCoreResult>(await rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal(4, result.Data!.Candidates[0].Senses.Count);
        var accepted = DictionaryAiCoreQualityContract.ApprovedCompactCore(work, result);
        Assert.Equal(new[] { "sense_make", "sense_do", "sense_cause" }, accepted.Data!.Candidates[0].Senses.Select(s => s.Reference));
        Assert.Equal(5, accepted.Data.Candidates[0].Senses.Sum(s => s.Translations.Count));
        DictionaryAiCoreQualityContract.RequireApproval(work, original);
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(work, accepted));
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(
            work with { Permit = work.Permit with { LeaseToken = Guid.NewGuid() } }, original));
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(
            work with { Request = request with { PageNumber = 3 } }, original));
        Assert.Equal(4, rig.Calls.Count);
        Assert.All(rig.Provider.Usage, usage => Assert.True(usage.IsSettled));
    }

    [Fact]
    public async Task NonpassFirstTranslationDoesNotShiftLaterOriginalVerificationReferences()
    {
        using var rig = new OpenAiDictionaryTestRig(); var original = Candidate();
        Respond(rig, original, item => item.Text == "create" ? "review" : "pass");
        var work = await rig.WorkAsync(Request());
        await rig.Provider.ExecuteLazyAsync(work, default);
        var accepted = DictionaryAiCoreQualityContract.ApprovedCompactCore(work, original);
        Assert.DoesNotContain(accepted.Data!.Candidates[0].Senses, s => s.Reference == "sense_make");
        Assert.Equal(new[] { "do", "make", "cause", "work" }, accepted.Data.Candidates[0].Senses.SelectMany(s => s.Translations).Select(t => t.TranslationText));
    }

    [Fact]
    public async Task NonpassMatchedFormBlocksEveryBundleOfItsOwner()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = Request() with { QueryText = "macht" };
        var original = Candidate(); original = original with { Data = original.Data! with
        { Candidates = [original.Data.Candidates[0] with { MatchType = "inflected_form",
            MatchedForm = new("macht", "finite", "indicative", "present", "third", "singular") }] } };
        Respond(rig, original, item => item.Kind == "form" ? "review" : "pass");
        var work = await rig.WorkAsync(request);
        Assert.Equal("no_supported_result", (await Assert.ThrowsAsync<DictionaryAiProviderException>(
            () => rig.Provider.ExecuteLazyAsync(work, default))).ReasonCode);
        Assert.Null(work.CoreQualityApproval);
    }

    [Theory]
    [InlineData("pass")]
    [InlineData("review")]
    public async Task AllPassAndAllHeldKeepTheirExistingSemantics(string verdict)
    {
        using var rig = new OpenAiDictionaryTestRig(); var original = Candidate();
        Respond(rig, original, _ => verdict); var work = await rig.WorkAsync(Request());
        if (verdict == "review")
        {
            await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default));
            Assert.Null(work.CoreQualityApproval);
        }
        else
        {
            await rig.Provider.ExecuteLazyAsync(work, default);
            Assert.Equal(DictionaryAiCoreQualityContract.Payload(original),
                DictionaryAiCoreQualityContract.Payload(DictionaryAiCoreQualityContract.ApprovedCompactCore(work, original)));
        }
    }

    [Fact]
    public async Task ExistingSenseTranslationContributionIsHeldTogetherWithoutDroppingOtherAcceptedSenses()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = Candidate(); var owner = original.Data!.Candidates[0]; var sense = owner.Senses[0];
        var request = Request() with { ExistingData = [new("lexeme_1", "machen", "simple",
            [new("existing_sense", sense.DefinitionText, "de", null, null, null,
                [new("existing_translation", "make", "en", null, null)])])] };
        original = original with { Data = original.Data with { Candidates = [owner with
            { Senses = [sense with { ExistingSenseRef = "existing_sense" }, owner.Senses[1]] }] } };
        Respond(rig, original, item => item.Text == "create" ? "review" : "pass");
        var work = await rig.WorkAsync(request); await rig.Provider.ExecuteLazyAsync(work, default);
        var accepted = DictionaryAiCoreQualityContract.ApprovedCompactCore(work, original);
        Assert.Equal("sense_do", Assert.Single(accepted.Data!.Candidates[0].Senses).Reference);
    }

    [Fact]
    public async Task IdentityParentStillRequiresEveryAnalysisToPass()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = new DictionaryVerbResolutionRequest("macht", "de", "de", "en", "de-verb-v1");
        var result = new DictionaryVerbResolutionResult(request.SchemaVersion, "query_resolution", "completed", new("word",
            [new("owner_a", "machen", "verb", "word", "simple", "inflected_form",
                new("macht", "finite", "indicative", "present", "third", "singular")),
             new("owner_b", "machen", "verb", "word", "simple", "inflected_form",
                new("macht", "finite", "indicative", "present", "second", "plural"))]), [], null);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var q = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(), OpenAiDictionaryTestRig.JsonOptions)!;
            var verification = new DictionaryAiCoreQualityResult(q.SchemaVersion, q.Stage, "completed", new(q.Candidates.Select(c =>
                new DictionaryAiCoreQualityAssessment(c.Reference, c.Reference == "owner_a" ? "pass" : "review",
                    c.Reference == "owner_a" ? [] : ["ownership_ambiguity"], c.Reference == "owner_a" ? null : "Synthetic identity review.")).ToArray()), [], null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(verification)).ToJsonString()));
        };
        var scope = new DictionaryAiWorkScope("query_resolution", request.SchemaVersion, "de-verb-v1", "macht", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Null(work.CoreQualityApproval);
    }
}
