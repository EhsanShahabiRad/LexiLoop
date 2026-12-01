using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryReviewFailureFlowTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string CapturedMachenAbstention = """
        {"schemaVersion":"lexiloop-ai-core-coverage-v2","stage":"sense_inventory","status":"uncertain","data":null,"correctionProposals":[],"reasonCode":"insufficient_confidence"}
        """;

    [Theory]
    [InlineData("sense_inventory", false)]
    [InlineData("sense_inventory", true)]
    [InlineData("translation_completion", false)]
    [InlineData("translation_completion", true)]
    [InlineData("grammar_morphology", false)]
    [InlineData("grammar_morphology", true)]
    [InlineData("lexical_relations", false)]
    [InlineData("lexical_relations", true)]
    [InlineData("pronunciation", false)]
    [InlineData("pronunciation", true)]
    [InlineData("core_coverage", false)]
    [InlineData("core_coverage", true)]
    public void ReviewParserRetainsValidatedFailureReasonsForEverySupportedStage(string operation, bool identity)
    {
        var (request, template) = DictionaryCorrectionContractTests.Fixture(operation);
        if (identity) request = DictionaryAiIdentityStageRequest.Create(request,
            new(DictionaryAiLexicalIdentity.Profile, "simple"));
        var work = DictionaryCorrectionContractTests.Work(request);
        foreach (var (status, reason) in new[]
        {
            ("uncertain", "insufficient_confidence"), ("refused", "provider_refusal"),
            ("invalid_input", "invalid_stage_input")
        })
        {
            var payload = JsonSerializer.SerializeToNode(template, template.GetType(), Json)!.AsObject();
            payload["schemaVersion"] = work.Scope.SchemaVersion;
            payload["status"] = status;
            payload["data"] = null;
            payload["correctionProposals"] = new JsonArray();
            payload["reasonCode"] = reason;
            var rejected = Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
                .ReadResponse(work, payload.ToJsonString(), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));
            Assert.Equal(reason, rejected.ReasonCode);
        }
    }

    [Theory]
    [InlineData(false, "uncertain", "insufficient_confidence", "no_supported_result")]
    [InlineData(true, "uncertain", "insufficient_confidence", "no_supported_result")]
    [InlineData(false, "refused", "provider_refusal", "provider_refusal")]
    [InlineData(true, "refused", "provider_refusal", "provider_refusal")]
    [InlineData(false, "invalid_input", "invalid_stage_input", "invalid_input")]
    [InlineData(true, "invalid_input", "invalid_stage_input", "invalid_input")]
    [InlineData(false, "transport_failure", null, "provider_unavailable")]
    [InlineData(true, "transport_failure", null, "provider_unavailable")]
    public async Task RealProviderReviewAndCoordinatorPreserveFailureThroughStorageMapping(
        bool identity, string status, string? reason, string expected)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = CoverageRequest(identity);
        var work = DictionaryCorrectionContractTests.Work(request);
        work = work with { Permit = (await rig.Authorizer.GetPermitAsync(work.Scope))! };
        var response = identity && status == "uncertain" ? CapturedMachenAbstention
            : JsonSerializer.Serialize(new DictionaryCoreCoverageResult(work.Scope.SchemaVersion, work.Scope.Stage,
                status, null, [], reason), Json);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : status == "transport_failure" ? OpenAiDictionaryTestRig.Reply("""{"error":{"code":"server_error"}}""", 500, 0)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(response).ToJsonString()));
        var runtime = new Runtime(work, rig.Clock.GetUtcNow().UtcDateTime);
        var processor = new DictionaryAiCoordinator(runtime, runtime, rig.Provider, rig.Provider, rig.Provider,
            rig.Provider, rig.Provider, rig.Provider, new Clock(rig.Clock), new(true, "v2"));

        Assert.True(await processor.ProcessNextAsync(CancellationToken.None));
        Assert.Equal(expected, runtime.FinishedReason);
        Assert.Equal(expected, runtime.Job.LastFailureCode);
        Assert.Equal(expected, runtime.Root.LastFailureCode);
        Assert.Equal(DictionaryQueryJobState.Failed, runtime.Job.State);
        Assert.Equal(DictionaryQueryExecutionState.Closed, runtime.Root.ExecutionState);
        Assert.Null(runtime.Root.CoreCompletedAtUtc);
        Assert.NotNull(runtime.Root.FirstUsableAtUtc);
        Assert.Equal(0, runtime.Commits);
        Assert.Equal(0, runtime.Captures);
        Assert.Equal(1, runtime.Finishes);
        Assert.Single(rig.Calls, call => call.IsCount);
        Assert.Equal(status == "transport_failure" ? 2 : 1, rig.Calls.Count(call => !call.IsCount));
        if (status != "transport_failure")
        {
            Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
            Assert.Equal(100, Assert.Single(rig.Provider.Usage).InputTokens);
        }
    }

    [Theory]
    [InlineData("wrong_reason")]
    [InlineData("non_null_data")]
    [InlineData("correction_on_failure")]
    public void InvalidAbstentionNeverPassesAProviderReasonThroughTheReviewBoundary(string mutation)
    {
        var work = DictionaryCorrectionContractTests.Work(CoverageRequest(true));
        var payload = JsonNode.Parse(CapturedMachenAbstention)!.AsObject();
        if (mutation == "wrong_reason") payload["reasonCode"] = "untrusted arbitrary provider text";
        if (mutation == "non_null_data") payload["data"] = new JsonObject();
        if (mutation == "correction_on_failure") payload["correctionProposals"] = new JsonArray(new JsonObject
        {
            ["targetRef"] = "sense_1", ["reasonCode"] = "uncertain_content",
            ["proposedText"] = null, ["proposedLanguage"] = null
        });
        var rejected = Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract().ReadResponse(
            work, payload.ToJsonString(), DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));
        Assert.NotEqual("insufficient_confidence", rejected.ReasonCode);
        Assert.NotEqual("untrusted arbitrary provider text", rejected.ReasonCode);
    }

    [Fact]
    public async Task V3DiagnosisWithoutUncertaintyStorageFailsClosedWithoutFakeCorrectionCapture()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = DictionaryCoverageDiagnosticsTests.Request();
        var work = DictionaryCorrectionContractTests.Work(request);
        work = work with { Permit = (await rig.Authorizer.GetPermitAsync(work.Scope))! };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                JsonSerializer.Serialize(DictionaryCoverageDiagnosticsTests.Uncertain(), Json)).ToJsonString()));
        var runtime = new Runtime(work, rig.Clock.GetUtcNow().UtcDateTime);
        var processor = new DictionaryAiCoordinator(runtime, runtime, rig.Provider, rig.Provider, rig.Provider,
            rig.Provider, rig.Provider, rig.Provider, new Clock(rig.Clock), new(true, "v2"));
        Assert.True(await processor.ProcessNextAsync(CancellationToken.None));
        Assert.Equal("persistence_unavailable", runtime.FinishedReason);
        Assert.Equal("persistence_unavailable", runtime.Root.LastFailureCode);
        Assert.Null(runtime.Root.CoreCompletedAtUtc);
        Assert.Equal(0, runtime.Commits);
        Assert.Equal(0, runtime.Captures);
        Assert.Equal(2, rig.Calls.Count);
    }

    [Theory]
    [InlineData("stored", "pending_review")]
    [InlineData("duplicate", "pending_review")]
    [InlineData("stale_context", "context_changed")]
    [InlineData("capacity_exhausted", "retention_capacity")]
    [InlineData("unavailable", "persistence_unavailable")]
    public async Task V3UncertaintyCoordinatorReportsTheActualCaptureOutcome(string status, string reason)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        work = work with { Permit = (await rig.Authorizer.GetPermitAsync(work.Scope))! };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                JsonSerializer.Serialize(DictionaryCoverageDiagnosticsTests.Uncertain(), Json)).ToJsonString()));
        var runtime = new CapturingRuntime(work, rig.Clock.GetUtcNow().UtcDateTime, status);
        var processor = new DictionaryAiCoordinator(runtime, runtime, rig.Provider, rig.Provider, rig.Provider,
            rig.Provider, rig.Provider, rig.Provider, new Clock(rig.Clock), new(true, "v2"));
        Assert.True(await processor.ProcessNextAsync(default));
        Assert.Equal(reason, runtime.FinishedReason);
        Assert.Equal(reason, runtime.Root.LastFailureCode);
        Assert.Equal(1, runtime.UncertaintyCaptures);
        Assert.Equal(0, runtime.Captures);
        Assert.Equal(0, runtime.Commits);
        Assert.Null(runtime.Root.CoreCompletedAtUtc);
        Assert.Equal(2, rig.Calls.Count);
    }

    private static object CoverageRequest(bool identity)
    {
        var senses = Enumerable.Range(1, 22).Select(index => new DictionaryAiSenseContext(
            "sense_" + index, "existing English gloss " + index, "en", null, null, null,
            [new("translation_" + index, "existing English gloss " + index, "en", null, null)])).ToArray();
        var request = new DictionaryCoreCoverageRequest("machen", "de", "de", "en", "de-verb-v1",
            new("lexeme_1", "machen", "verb", "word", senses));
        return identity ? DictionaryAiIdentityStageRequest.Create(request,
            new(DictionaryAiLexicalIdentity.Profile, "simple")) : request;
    }

    private sealed class Clock(TimeProvider clock) : IDateTimeProvider
    {
        public DateTime UtcNow => clock.GetUtcNow().UtcDateTime;
    }

    private class Runtime : IDictionaryAiRuntimeStore, IDictionaryQueryOperationStore,
        IDictionaryCorrectionCaptureStore, IDictionaryResolutionStore
    {
        private readonly DictionaryAiStageWork work;
        private readonly DateTime now;
        private bool acquired;
        internal readonly DictionaryQueryOperation Root;
        internal readonly DictionaryQueryJob Job;
        internal string? FinishedReason;
        internal int Commits;
        internal int Captures;
        internal int Finishes;

        internal Runtime(DictionaryAiStageWork work, DateTime now)
        {
            this.work = work;
            this.now = now;
            var learning = Guid.NewGuid();
            Root = new("machen", learning, learning, Guid.NewGuid(), Guid.NewGuid(), "{}", now, now);
            Root.Start(now);
            Root.BeginDiscovery(now);
            Root.AcceptPage(1, true, 1, now);
            Root.PublishMember(now);
            Job = new(Root.Id, DictionaryQueryJobPurpose.Assessment, DictionaryAiStage.SenseInventory,
                work.Scope.SchemaVersion, null, null, work.LexemeId, now);
            Job.Acquire(work.Permit.WorkItemId, "{}", now, Root.ExpiresAtUtc);
        }

        public bool Enabled => true;
        public Task<DictionaryAiStageWork?> AcquireQueryJobAsync(CancellationToken cancellationToken)
        {
            var result = acquired ? null : work;
            acquired = true;
            return Task.FromResult(result);
        }

        public Task CommitQueryJobAsync(DictionaryAiStageWork stage, object result, CancellationToken cancellationToken)
        {
            Commits++;
            throw new InvalidOperationException("A failed assessment must not reach canonical commit.");
        }

        public Task FinishQueryJobAsync(DictionaryAiStageWork stage, string? failure, CancellationToken cancellationToken)
        {
            Finishes++;
            var safe = (string)typeof(EfDictionaryAiRuntimeStore).GetMethod("SafeQueryFailure",
                BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [failure!])!;
            FinishedReason = failure;
            Job.Finish(now, safe);
            Root.RecordFailure(safe, now);
            Root.Close(now, safe);
            return Task.CompletedTask;
        }

        public Task<DictionaryCorrectionCaptureResult> CaptureAsync(DictionaryAiStageWork stage,
            DictionaryAiReviewRequired review, CancellationToken cancellationToken)
        {
            Captures++;
            throw new InvalidOperationException("Abstention must not create a correction proposal.");
        }

        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope,
            CancellationToken cancellationToken = default) => ValueTask.FromResult<DictionaryAiWorkPermit?>(work.Permit);
        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(DictionaryResolutionQuery query,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Unexpected canonical read.");
        public Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(DictionaryResolutionRequest request,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Unexpected discovery.");
        public Task<DictionaryAiStageWork?> AcquireAsync(DictionaryResolutionRequest request,
            DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadlineUtc,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Unexpected legacy acquisition.");
        public Task CommitAsync(DictionaryAiStageWork stage, object result, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected legacy commit.");
        public Task FinishAsync(DictionaryAiStageWork stage, string? failureCode, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected legacy finish.");
        public Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request, DateTime requestedAtUtc,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Unexpected admission.");
        public Task<DictionaryQueryReadResult> ReadAsync(Guid operationId, DictionaryQueryResultCursor? cursor,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Unexpected read.");
        public Task RequestOptionalAsync(Guid operationId, IReadOnlyList<string> stages, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected optional work.");
        public Task CancelAsync(Guid operationId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected cancellation.");
    }

    private sealed class CapturingRuntime(DictionaryAiStageWork work, DateTime now, string status)
        : Runtime(work, now), IDictionaryUncertaintyCaptureStore
    {
        internal int UncertaintyCaptures;
        public Task<DictionaryCorrectionCaptureResult> CaptureUncertaintyAsync(DictionaryAiStageWork stage,
            DictionaryAiUncertaintyReviewRequired review, CancellationToken token)
        {
            Assert.Same(work, stage);
            Assert.Same(stage, review.Work);
            UncertaintyCaptures++;
            return Task.FromResult(new DictionaryCorrectionCaptureResult(status));
        }
    }
}

