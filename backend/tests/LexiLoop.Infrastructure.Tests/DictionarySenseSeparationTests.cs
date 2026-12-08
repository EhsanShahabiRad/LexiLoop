using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionarySenseSeparationTests
{
    [Fact]
    public async Task DistinctMeaningsKeepTheirOwnDefinitionsWhileGenuineEquivalentsStayTogether()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = DictionaryReferenceDefinitionTests.Core();
        var work = await rig.WorkAsync(DictionaryReferenceDefinitionTests.CoreRequest());
        Respond(rig, original);
        var result = Assert.IsType<DictionaryVerbCoreV2Result>(await rig.Provider.ExecuteLazyAsync(work, default));
        var accepted = DictionaryAiCoreQualityContract.ApprovedReferenceCore(work, result);
        var senses = accepted.Data!.Candidates.Single().Senses;
        Assert.Equal(4, senses.Count);
        Assert.Equal(4, senses.Select(s => s.ReferenceDefinition.Text).Distinct().Count());
        Assert.Equal(new[] { "make", "create" }, senses[0].Translations.Select(t => t.TranslationText));
        Assert.Equal("to produce or create something", senses[0].ReferenceDefinition.Text);
        Assert.Contains("make", senses[2].Translations.Select(t => t.TranslationText));
        Assert.Equal("to cause something to happen", senses[2].ReferenceDefinition.Text);

        var quality = DictionaryAiCoreQualityContract.Create(work, original);
        Assert.Equal(DictionaryAiCoreQualityContract.ReferenceSchemaVersion, quality.SchemaVersion);
        foreach (var sense in senses)
        {
            var ownerSense = quality.ExistingData.GetProperty("owners")[0].GetProperty("senses")
                .EnumerateArray().Single(s => s.GetProperty("reference").GetString() == sense.Reference);
            Assert.Equal(sense.DefinitionText, ownerSense.GetProperty("definitionText").GetString());
            Assert.Equal(sense.ReferenceDefinition.Text, ownerSense.GetProperty("referenceDefinition").GetProperty("text").GetString());
            Assert.Equal(sense.Translations.Count, ownerSense.GetProperty("translations").GetArrayLength());
            Assert.Contains(quality.Candidates, i => i.Kind == "reference_definition" && i.ParentSenseRef == sense.Reference);
        }
        var generation = Body(rig.Calls.Single(c => !c.IsCount && !c.IsQuality));
        var verifier = Body(rig.Calls.Single(c => !c.IsCount && c.IsQuality));
        Assert.Contains("Separate genuinely different German meanings", generation["instructions"]!.GetValue<string>());
        Assert.Contains("Keep genuine same-sense equivalents together", generation["instructions"]!.GetValue<string>());
        Assert.Contains("every attached English equivalent", generation["instructions"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("each complete sense bundle", verifier["instructions"]!.GetValue<string>());
        Assert.Contains("translation_mismatch", verifier["instructions"]!.GetValue<string>());
        Assert.Contains("not merely against the lemma", verifier["instructions"]!.GetValue<string>());
        Assert.Equal(DictionaryLazyContract.CoreV2Schema, JsonNode.Parse(generation["input"]!.GetValue<string>())!["schemaVersion"]!.GetValue<string>());
        Assert.Equal("lexiloop-openai-reference-definition-prompt-v2", OpenAiDictionaryPolicy.ReferenceDefinitionPromptVersion);
        Assert.Equal("lexiloop-openai-core-quality-prompt-v3", DictionaryAiCoreQualityContract.ReferencePromptVersion);
        AssertCountParityAndSettledUsage(rig);
    }

    [Fact]
    public async Task MergedSourceMeaningCannotBePublishedEvenWithPassingTranslationsAndDefinition()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = DictionaryReferenceDefinitionTests.Core();
        var owner = original.Data!.Candidates.Single();
        original = original with { Data = original.Data with { Candidates = [owner with
        {
            Senses = owner.Senses.Select(s => s.Reference == "sense_make"
                ? s with { DefinitionText = "etwas herstellen oder eine Handlung ausführen",
                    ReferenceDefinition = new("assessed", "en", "to create something or perform an action", null) } : s).ToArray()
        }] } };
        Respond(rig, original, i => i.Kind == "sense" && i.Reference == "sense_make"
            ? ("review", "ownership_ambiguity") : ("pass", null));
        var work = await rig.WorkAsync(DictionaryReferenceDefinitionTests.CoreRequest());
        await rig.Provider.ExecuteLazyAsync(work, default);
        var accepted = DictionaryAiCoreQualityContract.ApprovedReferenceCore(work, original);
        Assert.DoesNotContain(accepted.Data!.Candidates.Single().Senses, s => s.Reference == "sense_make");
        Assert.Equal(3, accepted.Data.Candidates.Single().Senses.Count);
        Assert.Equal(4, original.Data.Candidates.Single().Senses.Count);
        DictionaryAiCoreQualityContract.RequireApproval(work, original);
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(work, accepted));
        AssertCountParityAndSettledUsage(rig);
    }

    [Theory]
    [InlineData("review")]
    [InlineData("reject")]
    [InlineData("uncertain")]
    public async Task AnIncompatibleEquivalentHoldsItsWholeSenseInsteadOfSilentlyTrimmingIt(string verdict)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = DictionaryReferenceDefinitionTests.Core();
        var owner = original.Data!.Candidates.Single();
        original = original with { Data = original.Data with { Candidates = [owner with
        {
            Senses = owner.Senses.Select(s => s.Reference == "sense_make"
                ? s with { Translations = [.. s.Translations, new("claim", null, null, null)] } : s).ToArray()
        }] } };
        Respond(rig, original, i => i.Kind == "translation" && i.Text == "claim"
            ? (verdict, "translation_mismatch") : ("pass", null));
        var work = await rig.WorkAsync(DictionaryReferenceDefinitionTests.CoreRequest());
        await rig.Provider.ExecuteLazyAsync(work, default);
        var accepted = DictionaryAiCoreQualityContract.ApprovedReferenceCore(work, original);
        Assert.DoesNotContain(accepted.Data!.Candidates.Single().Senses, s => s.Reference == "sense_make");
        Assert.Equal(3, accepted.Data.Candidates.Single().Senses.Count);
        var proof = new DictionaryAiCoreQualityContract().ReadResponse(DictionaryAiCoreQualityContract.Create(work, original),
            rig.Authorizer.QualityRecords.Last().Verification!);
        Assert.Equal("partial", DictionaryAiCoreQualityContract.AcceptanceState(work, original, proof));
        Assert.Contains(proof.Data!.CandidateAssessments, a => a.Verdict == verdict && a.ReasonCodes.Contains("translation_mismatch"));
        AssertCountParityAndSettledUsage(rig);
    }

    [Fact]
    public async Task FocusedDefinitionMismatchIsHeldWithoutChangingTheSuppliedCanonicalMeaning()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var input = DictionaryReferenceDefinitionTests.Focus();
        var original = DictionaryReferenceDefinitionTests.Details(input,
            new("assessed", "en", "to assert that something is true", null));
        Respond(rig, original, _ => ("review", "ownership_ambiguity"));
        var work = await rig.WorkAsync(input);
        var outcome = Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work, default));
        Assert.IsType<DictionarySenseDetailsV2Result>(outcome.Result);
        Assert.False(DictionaryAiCoreQualityContract.DefinitionApproved(work, original, "sense_1"));
        var quality = DictionaryAiCoreQualityContract.Create(work, original);
        var item = Assert.Single(quality.Candidates);
        Assert.Equal("reference_definition", item.Kind);
        Assert.Equal("sense_1", item.ParentSenseRef);
        Assert.Contains("existieren; vorhanden sein", quality.ExistingData.GetRawText());
        Assert.Contains("be", quality.ExistingData.GetRawText());
        Assert.Equal("existieren; vorhanden sein", input.ExistingData.Senses.Single().DefinitionText);
        var prompt = Body(rig.Calls.Single(c => !c.IsCount && !c.IsQuality))["instructions"]!.GetValue<string>();
        Assert.Contains("Do not broaden a reference definition", prompt);
        Assert.Contains("Do not add or split senses", prompt);
        AssertCountParityAndSettledUsage(rig);
    }

    [Fact]
    public async Task ConflictingCachedContextCanRemainUncertainWithoutGuessingOrAnExtraVerifierCall()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var input = DictionaryReferenceDefinitionTests.Focus() with { ExistingDetailsReady = true };
        var original = DictionaryReferenceDefinitionTests.Details(input,
            new("uncertain", "en", null, "conflicting_evidence"));
        Respond(rig, original);
        var work = await rig.WorkAsync(input);
        var outcome = Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteLazyAsync(work, default));
        var result = Assert.IsType<DictionarySenseDetailsV2Result>(outcome.Result);
        Assert.Null(result.Data!.ReferenceDefinition.Text);
        Assert.Equal("conflicting_evidence", result.Data.ReferenceDefinition.ReasonCode);
        Assert.Empty(result.CorrectionProposals);
        Assert.Empty(rig.Authorizer.QualityRecords);
        Assert.Equal(2, rig.Calls.Count);
        Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
    }

    [Fact]
    public async Task LegacyCoreAndVerifierDoNotReceiveTheNewReferenceParentInstructions()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = DictionaryCompactBundleQualityTests.Candidate();
        DictionaryCompactBundleQualityTests.Respond(rig, original, _ => "pass");
        var work = await rig.WorkAsync(DictionaryCompactBundleQualityTests.Request());
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.DoesNotContain("Separate genuinely different German meanings",
            Body(rig.Calls.Single(c => !c.IsCount && !c.IsQuality))["instructions"]!.GetValue<string>());
        var quality = Body(rig.Calls.Single(c => !c.IsCount && c.IsQuality));
        Assert.DoesNotContain("each complete sense bundle", quality["instructions"]!.GetValue<string>());
        Assert.Equal(DictionaryAiCoreQualityContract.SchemaVersion,
            JsonNode.Parse(quality["input"]!.GetValue<string>())!["schemaVersion"]!.GetValue<string>());
        Assert.Equal("lexiloop-openai-core-quality-prompt-v1", DictionaryAiCoreQualityContract.PromptVersion);
        AssertCountParityAndSettledUsage(rig);
    }

    private static JsonObject Body(OpenAiDictionaryTestRig.CapturedRequest call) => JsonNode.Parse(call.Body)!.AsObject();

    private static void AssertCountParityAndSettledUsage(OpenAiDictionaryTestRig rig)
    {
        Assert.Equal(4, rig.Calls.Count);
        foreach (var quality in new[] { false, true })
        {
            var count = Body(rig.Calls.Single(c => c.IsCount && c.IsQuality == quality));
            var generation = Body(rig.Calls.Single(c => !c.IsCount && c.IsQuality == quality));
            Assert.Equal(count["instructions"]!.GetValue<string>(), generation["instructions"]!.GetValue<string>());
            Assert.Equal(count["input"]!.GetValue<string>(), generation["input"]!.GetValue<string>());
            Assert.Equal(count["text"]!.ToJsonString(), generation["text"]!.ToJsonString());
        }
        Assert.All(rig.Provider.Usage, u => Assert.True(u.IsSettled));
    }

    private static void Respond(OpenAiDictionaryTestRig rig, object candidate,
        Func<DictionaryAiCoreQualityItem, (string Verdict, string? Reason)>? assess = null)
    {
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(DictionaryAiCoreQualityContract.Payload(candidate)).ToJsonString()));
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var request = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(
                Body(call)["input"]!.GetValue<string>(), OpenAiDictionaryTestRig.JsonOptions)!;
            var result = new DictionaryAiCoreQualityResult(request.SchemaVersion, request.Stage, "completed",
                new(request.Candidates.Select(i =>
                {
                    var (verdict, reason) = assess?.Invoke(i) ?? ("pass", null);
                    return new DictionaryAiCoreQualityAssessment(i.Reference, verdict,
                        verdict == "pass" ? [] : [reason!], verdict == "pass" ? null : "Synthetic semantic assessment.");
                }).ToArray()), [], null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        };
    }
}
