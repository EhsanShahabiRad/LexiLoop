using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoreQualityGateTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] CapturedEnglishDefinitions =
    [
        "German equivalent of “do” or “make”; used as a general verb for carrying out an action or activity when the more specific verb is not used.",
        "To do or carry out something for someone, or to perform a task or favor for them.",
        "To take place or happen, especially of an event or occasion.",
        "To get on with someone or something; to have a particular relationship or be compatible.",
        "To make oneself comfortable or settle in a place.",
        "To pretend or act as if one were a particular person or thing, especially in play.",
    ];

    [Fact]
    public async Task CapturedSixEnglishDefinitionsCannotReachApprovalWhenIndependentVerifierRejectsTheirLanguage()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, CapturedEnglishDefinitions);
        var work = await rig.WorkAsync(request);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        DictionaryAiCoreQualityRequest? observed = null;
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultQualityReply(call));
            observed = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(), Json)!;
            var verdict = Verdict(observed, item => item.Kind == "sense"
                ? new(item.Reference, "reject", ["wrong_language"], "English prose is labeled as a German definition.")
                : new(item.Reference, "pass", [], null));
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(verdict, Json)).ToJsonString()));
        };
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Equal("no_supported_result", error.ReasonCode);
        Assert.Null(work.CoreQualityApproval);
        Assert.NotNull(observed);
        Assert.Equal(CapturedEnglishDefinitions, observed.Candidates.Where(item => item.Kind == "sense").Select(item => item.Text));
        Assert.All(observed.Candidates.Where(item => item.Kind == "sense"), item => Assert.Equal("de", item.Language));
        Assert.Equal(4, rig.Calls.Count);
        Assert.Equal(2, rig.Provider.Usage.Count);
        Assert.All(rig.Provider.Usage, item => Assert.True(item.IsSettled));
        Assert.Equal(2, rig.Authorizer.QualityRecords.Count);
        Assert.Contains("wrong_language", rig.Authorizer.QualityRecords[1].Verification!);
        var verifierCount = rig.Calls.Single(item => item.IsQuality && item.IsCount);
        var verifierGeneration = rig.Calls.Single(item => item.IsQuality && !item.IsCount);
        var counted = JsonNode.Parse(verifierCount.Body)!;
        var generated = JsonNode.Parse(verifierGeneration.Body)!;
        Assert.Equal(counted["input"]!.ToJsonString(), generated["input"]!.ToJsonString());
        Assert.Equal(counted["instructions"]!.ToJsonString(), generated["instructions"]!.ToJsonString());
        Assert.Equal(counted["text"]!.ToJsonString(), generated["text"]!.ToJsonString());
        Assert.Contains("NEW sense definitions must be written in German", generated["instructions"]!.GetValue<string>());
    }

    [Fact]
    public async Task ValidIndependentPassCreatesExactBoundProofAndMissingProofBlocksBeforeOpeningDatabase()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = await rig.WorkAsync(request);
        var store = new EfDictionaryAiRuntimeStore(new DbContextOptionsBuilder<LexiLoopDbContext>().Options, new Clock());
        var missing = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => store.CommitAsync(work, candidate, CancellationToken.None));
        Assert.Equal("no_supported_result", missing.ReasonCode);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.NotNull(work.CoreQualityApproval);
        DictionaryAiCoreQualityContract.RequireApproval(work, candidate);
        var changed = candidate with { Data = candidate.Data! with
        { NewSenses = [new("new_1", new("anderer Inhalt", "de", null, null, null))] } };
        Assert.Equal("context_changed", Assert.Throws<DictionaryAiProviderException>(() =>
            DictionaryAiCoreQualityContract.RequireApproval(work, changed)).ReasonCode);
        var stale = work with { Permit = work.Permit with { LeaseToken = Guid.NewGuid() } };
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(stale, candidate));
        Assert.DoesNotContain("coreQualityApproval", JsonSerializer.Serialize(work, Json));
        Assert.Equal(2, rig.Provider.Usage.Count);
        Assert.Equal(4, rig.Calls.Count);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("foreign")]
    [InlineData("verdict")]
    [InlineData("reason")]
    [InlineData("pass_reason")]
    [InlineData("pass_summary")]
    [InlineData("long_summary")]
    [InlineData("extra_field")]
    [InlineData("uncertain_data")]
    public void MalformedVerificationNeverCreatesAnApproval(string mutation)
    {
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = DictionaryCorrectionContractTests.Work(request);
        var quality = DictionaryAiCoreQualityContract.Create(work, candidate);
        var node = JsonSerializer.SerializeToNode(Verdict(quality), Json)!;
        var rows = node["data"]!["candidateAssessments"]!.AsArray();
        if (mutation == "missing") rows.RemoveAt(1);
        if (mutation == "duplicate") rows[1]!["reference"] = rows[0]!["reference"]!.GetValue<string>();
        if (mutation == "foreign") rows[0]!["reference"] = "foreign_candidate";
        if (mutation == "verdict") rows[0]!["verdict"] = "approve_now";
        if (mutation == "reason") { rows[0]!["verdict"] = "reject"; rows[0]!["reasonCodes"] = new JsonArray("invented"); rows[0]!["summary"] = "Reason"; }
        if (mutation == "pass_reason") rows[0]!["reasonCodes"] = new JsonArray("wrong_language");
        if (mutation == "pass_summary") rows[0]!["summary"] = "Looks fine";
        if (mutation == "long_summary") { rows[0]!["verdict"] = "reject"; rows[0]!["reasonCodes"] = new JsonArray("wrong_language"); rows[0]!["summary"] = new string('x', 513); }
        if (mutation == "extra_field") rows[0]!["confidence"] = 1;
        if (mutation == "uncertain_data") { node["status"] = "uncertain"; node["reasonCode"] = "insufficient_confidence"; }
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiCoreQualityContract().ReadResponse(quality, node.ToJsonString()));
        Assert.Null(work.CoreQualityApproval);
    }

    [Theory]
    [InlineData("review", "duplicate_content")]
    [InlineData("reject", "unsupported_meaning")]
    [InlineData("uncertain", "ownership_ambiguity")]
    public void AnyNonpassVerdictBlocksTheWholeParent(string verdict, string reason)
    {
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = DictionaryCorrectionContractTests.Work(request);
        var quality = DictionaryAiCoreQualityContract.Create(work, candidate);
        var result = Verdict(quality, item => new(item.Reference, verdict, [reason], "This candidate requires review."));
        new DictionaryAiCoreQualityContract().ValidateResult(quality, result);
        Assert.Throws<DictionaryAiProviderException>(() => work.ApproveCoreQuality(candidate, result));
        Assert.Null(work.CoreQualityApproval);
    }

    [Fact]
    public async Task VerifierTimeoutLeavesPreparedEvidenceAndNeverCreatesProof()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = await rig.WorkAsync(request);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        rig.QualityRespond = (call, _) => call.IsCount ? Task.FromResult(rig.DefaultQualityReply(call))
            : throw new HttpRequestException("Synthetic verifier connection failure.");
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Null(work.CoreQualityApproval);
        Assert.Single(rig.Authorizer.QualityRecords);
        Assert.Null(rig.Authorizer.QualityRecords[0].Verification);
        Assert.Equal(4, rig.Calls.Count);
        Assert.Single(rig.Calls, item => item.IsQuality && !item.IsCount);
    }

    [Fact]
    public void CountAttemptTwoIsBoundedAndThirdRemainsInvalid()
    {
        var now = DateTime.UtcNow;
        _ = new LexiLoop.Domain.Models.Dictionary.DictionaryQueryAttempt(Guid.NewGuid(), Guid.NewGuid(),
            LexiLoop.Domain.Models.Dictionary.DictionaryQueryRequestKind.InputCount, 2, null, null, 0, 0, "fixture", "fixture", now);
        Assert.Throws<ArgumentException>(() => new LexiLoop.Domain.Models.Dictionary.DictionaryQueryAttempt(Guid.NewGuid(), Guid.NewGuid(),
            LexiLoop.Domain.Models.Dictionary.DictionaryQueryRequestKind.InputCount, 3, null, null, 0, 0, "fixture", "fixture", now));
    }

    [Fact]
    public async Task UnpersistedColdOwnerUsesTheSameQualityGateBeforeAnyIdentityCommit()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var core = new DictionaryAiSenseInventoryRequest("machen", "de", "de", "en", "de-verb-v1",
            new("lexeme_1", "machen", "verb", "word", []));
        var request = DictionaryAiIdentityStageRequest.Create(core, new(DictionaryAiLexicalIdentity.Profile, "simple"));
        var candidate = new DictionaryAiSenseInventoryResult(request.SchemaVersion, request.Stage, "completed",
            new([], [new("etwas herstellen", "de", null, null, null)]), [], null);
        var work = (await rig.WorkAsync(request)) with { LexemeId = null };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        Assert.IsType<DictionaryAiAcceptedStage>(await rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        DictionaryAiCoreQualityContract.RequireApproval(work, candidate);
        Assert.NotNull(work.CoreQualityApproval);
        Assert.Equal(4, rig.Calls.Count);
        Assert.Equal(2, rig.Authorizer.QualityRecords.Count);
    }

    [Fact]
    public async Task AConsumedGeneratorRetryLeavesNoQualitySlotOrApproval()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = await rig.WorkAsync(request);
        var attempts = 0;
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : ++attempts == 1 ? OpenAiDictionaryTestRig.Reply("""{"error":{"code":"server_error"}}""", 503, 0)
                : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Equal("no_supported_result", error.ReasonCode);
        Assert.Equal(3, rig.Calls.Count);
        Assert.DoesNotContain(rig.Calls, item => item.IsQuality);
        Assert.Null(work.CoreQualityApproval);
        Assert.Empty(rig.Authorizer.QualityRecords);
    }

    [Fact]
    public async Task CancellationAtVerifierCountDoesNotApproveOrContinueGeneration()
    {
        using var rig = new OpenAiDictionaryTestRig();
        using var cancelled = new CancellationTokenSource();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = await rig.WorkAsync(request);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        rig.QualityRespond = (_, _) =>
        {
            cancelled.Cancel();
            throw new OperationCanceledException(cancelled.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Provider.ExecuteForReviewAsync(work, cancelled.Token));
        Assert.Null(work.CoreQualityApproval);
        Assert.Single(rig.Authorizer.QualityRecords);
        Assert.Equal(3, rig.Calls.Count);
    }


    [Fact]
    public void PrivateEvidenceCannotHideChangesToTheOriginalContextOrAdmitForeignFields()
    {
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var baseContext = new JsonObject
        {
            ["schemaVersion"] = "lexiloop-query-job-context-v3",
            ["request"] = JsonSerializer.SerializeToNode(request, Json),
            ["binding"] = new JsonObject { ["revision"] = 1 }
        };
        var stored = (JsonObject)baseContext.DeepClone();
        stored["qualityGate"] = new JsonObject
        {
            ["schemaVersion"] = "lexiloop-core-quality-evidence-v1",
            ["workItemId"] = Guid.NewGuid().ToString(),
            ["parentSchemaVersion"] = request.SchemaVersion,
            ["wireSchemaVersion"] = DictionaryAiCoreQualityContract.SchemaVersion,
            ["promptVersion"] = DictionaryAiCoreQualityContract.PromptVersion,
            ["limitsVersion"] = DictionaryAiCoreQualityContract.LimitsVersion,
            ["state"] = "prepared",
            ["candidate"] = JsonSerializer.SerializeToNode(candidate, Json),
            ["verification"] = null,
            ["updatedAtUtc"] = DateTime.UtcNow
        };
        var method = typeof(EfDictionaryAiRuntimeStore).GetMethod("WithoutCoreQuality",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        string Strip(JsonObject value) => (string)method.Invoke(null, [value.ToJsonString()])!;
        Assert.True(JsonNode.DeepEquals(baseContext, JsonNode.Parse(Strip(stored))));
        stored["binding"]!["revision"] = 2;
        Assert.False(JsonNode.DeepEquals(baseContext, JsonNode.Parse(Strip(stored))));
        stored["qualityGate"]!["unknown"] = true;
        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => Strip(stored));
        Assert.Equal("context_changed", Assert.IsType<DictionaryAiProviderException>(error.InnerException).ReasonCode);
    }

    [Fact]
    public void RecordedVerificationMustMatchTheApprovedVerdictExactly()
    {
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = DictionaryCorrectionContractTests.Work(request);
        var quality = DictionaryAiCoreQualityContract.Create(work, candidate);
        var verdict = Verdict(quality);
        work.ApproveCoreQuality(candidate, verdict);
        DictionaryAiCoreQualityContract.RequireRecordedApproval(work, candidate, JsonSerializer.Serialize(verdict, Json));
        var modified = Verdict(quality, item => new(item.Reference, "review", ["duplicate_content"], "Potential overlap."));
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireRecordedApproval(
            work, candidate, JsonSerializer.Serialize(modified, Json)));
    }


    [Fact]
    public async Task CandidateChangedWhileVerifierRunsCannotInheritItsPass()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = await rig.WorkAsync(request);
        DictionaryCoreCoverageDiagnosticResult? actual = null;
        rig.Authorizer.QualityObserver = (value, verification) =>
        { if (verification is null) actual = (DictionaryCoreCoverageDiagnosticResult)value; };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(candidate, Json)).ToJsonString()));
        rig.QualityRespond = (call, _) =>
        {
            if (!call.IsCount)
                Assert.IsAssignableFrom<IList<DictionaryCoreCoverageSense>>(actual!.Data!.NewSenses)[0] =
                    new("new_1", new("English substituted after counting", "de", null, null, null));
            return Task.FromResult(rig.DefaultQualityReply(call));
        };
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteForReviewAsync(work, CancellationToken.None));
        Assert.Equal("context_changed", error.ReasonCode);
        Assert.Null(work.CoreQualityApproval);
        Assert.Single(rig.Authorizer.QualityRecords);
    }

    [Fact]
    public void PersistenceFreezesTheApprovedContentInsteadOfSharingMutableCandidateLists()
    {
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var candidate = Candidate(request, ["etwas herstellen"]);
        var work = DictionaryCorrectionContractTests.Work(request);
        work.ApproveCoreQuality(candidate, Verdict(DictionaryAiCoreQualityContract.Create(work, candidate)));
        var frozen = Assert.IsType<DictionaryCoreCoverageDiagnosticResult>(
            DictionaryAiCoreQualityContract.FreezeForPersistence(work, candidate));
        Assert.IsAssignableFrom<IList<DictionaryCoreCoverageSense>>(candidate.Data!.NewSenses)[0] =
            new("new_1", new("changed after the guard", "de", null, null, null));
        Assert.Equal("etwas herstellen", frozen.Data!.NewSenses[0].Sense.DefinitionText);
        DictionaryAiCoreQualityContract.RequireApproval(work, frozen);
        Assert.Throws<DictionaryAiProviderException>(() => DictionaryAiCoreQualityContract.RequireApproval(work, candidate));
    }


    private static DictionaryCoreCoverageDiagnosticResult Candidate(DictionaryAiIdentityStageRequest request, string[] definitions) =>
        new(request.SchemaVersion, request.Stage, "completed",
            new("assessed", ["sense_1"], definitions.Select((text, index) => new DictionaryCoreCoverageSense(
                    "new_" + (index + 1), new(text, "de", null, null, null))).ToArray(), ["translation_1"],
                definitions.Select((_, index) => new DictionaryAiNewTranslation("new_" + (index + 1),
                    "produce " + (index + 1), "en", null, null, null)).ToArray()), [], null, null);

    private static DictionaryAiCoreQualityResult Verdict(DictionaryAiCoreQualityRequest request,
        Func<DictionaryAiCoreQualityItem, DictionaryAiCoreQualityAssessment>? assess = null) =>
        new(request.SchemaVersion, request.Stage, "completed", new(request.Candidates.Select(item =>
            assess is null ? new(item.Reference, "pass", [], null) : assess(item)).ToArray()), [], null);

    private sealed class Clock : LexiLoop.Application.Common.Interfaces.IDateTimeProvider
    { public DateTime UtcNow => DateTime.UtcNow; }
}

