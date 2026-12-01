using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryUncertaintyReviewTests
{
    [Fact]
    public void ValidDiagnosisBecomesAnImmutableNonExecutableObservation()
    {
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        var sourceRefs = new[] { "sense_1" };
        var initial = DictionaryCoverageDiagnosticsTests.Uncertain();
        var result = initial with { FailureDetails = initial.FailureDetails! with { AffectedRefs = sourceRefs } };
        var review = Classify(work, result);
        var payload = DictionaryUncertaintyReviewContract.Payload(work, review.FailureDetails);
        var observation = DictionaryUncertaintyReviewContract.ReadPayload(payload);
        Assert.Equal("insufficient_confidence", observation.ReasonCode);
        Assert.Equal(result.FailureDetails!.Summary, observation.FailureDetails.Summary);
        Assert.True(DictionaryUncertaintyReviewContract.IsUncertainty(payload));
        var node = JsonNode.Parse(payload)!;
        Assert.Null(node["data"]);
        Assert.Null(node["suggestions"]);
        Assert.Null(node["requestBody"]);
        sourceRefs[0] = "foreign_1";
        Assert.Equal("sense_1", Assert.Single(review.FailureDetails.AffectedRefs));
    }

    [Theory]
    [InlineData("stored", "correction_required")]
    [InlineData("duplicate", "correction_required")]
    [InlineData("stale_context", "context_changed")]
    [InlineData("capacity_exhausted", "retention_capacity")]
    [InlineData("unavailable", "persistence_unavailable")]
    public async Task CaptureMustConfirmStorageBeforeTheStageReportsPendingReview(string status, string reason)
    {
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        var review = Classify(work, DictionaryCoverageDiagnosticsTests.Uncertain());
        var store = new CaptureStore(status);
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            DictionaryCorrectionExecution.UnwrapAsync(work, review, store, default));
        Assert.Equal(reason, failure.ReasonCode);
        Assert.Same(review.FailureDetails, failure.FailureDetails);
        Assert.Equal(1, store.Captures);
        Assert.Equal(0, store.Commits);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            DictionaryCorrectionExecution.UnwrapAsync(work with { }, review, store, default));
        Assert.Equal(1, store.Captures);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("foreign")]
    [InlineData("control")]
    public void UnsafeUncertaintyCannotEnterThePrivateObservationContract(string mutation)
    {
        var work = DictionaryCorrectionContractTests.Work(DictionaryCoverageDiagnosticsTests.Request());
        var payload = DictionaryUncertaintyReviewContract.Payload(work, DictionaryCoverageDiagnosticsTests.Uncertain().FailureDetails!);
        var node = JsonNode.Parse(payload)!;
        if (mutation == "unknown") node["executablePatch"] = "apply";
        if (mutation == "foreign") node["failureDetails"]!["affectedRefs"]![0] = "not-owned";
        if (mutation == "control") node["failureDetails"]!["summary"] = "bad\u0000text";
        var invalid = mutation == "duplicate" ? payload.Replace("\"reasonCode\":", "\"reasonCode\":\"insufficient_confidence\",\"reasonCode\":") : node.ToJsonString();
        Assert.Throws<DictionaryAiContractException>(() => DictionaryUncertaintyReviewContract.ReadPayload(invalid));
    }

    [Fact]
    public void ConfirmationIsExplicitAndOrdinaryPatchesRemainStrict()
    {
        Assert.Throws<ArgumentException>(() => DictionaryCorrectionReviewPatch.Parse(DictionaryCorrectionReviewPatch.Confirmation));
        Assert.Empty(DictionaryCorrectionReviewPatch.Parse(DictionaryCorrectionReviewPatch.Confirmation, allowConfirmation: true));
        var command = new DictionaryReviewCommand(Guid.NewGuid(), Guid.NewGuid(), 1,
            DictionaryCorrectionReviewAction.Edited, Guid.NewGuid(), Patch: DictionaryCorrectionReviewPatch.Confirmation);
        Assert.Throws<ArgumentException>(() => DictionaryCorrectionReviewService.ValidateCommand(command));
        DictionaryCorrectionReviewService.ValidateCommand(command with { Reason = "Reviewed the captured sense ownership." });
    }

    private static DictionaryAiUncertaintyReviewRequired Classify(DictionaryAiStageWork work,
        DictionaryCoreCoverageDiagnosticResult result) =>
        Assert.IsType<DictionaryAiUncertaintyReviewRequired>(new DictionaryCorrectionContract().Classify(work, result,
            DictionaryCorrectionContractTests.Provenance, Guid.NewGuid()));

    private sealed class CaptureStore(string status) : IDictionaryAiRuntimeStore, IDictionaryUncertaintyCaptureStore
    {
        internal int Captures, Commits;
        public Task<DictionaryCorrectionCaptureResult> CaptureUncertaintyAsync(DictionaryAiStageWork work,
            DictionaryAiUncertaintyReviewRequired review, CancellationToken token)
        { Captures++; Assert.Same(work, review.Work); return Task.FromResult(new DictionaryCorrectionCaptureResult(status)); }
        public Task CommitAsync(DictionaryAiStageWork work, object result, CancellationToken token)
        { Commits++; return Task.CompletedTask; }
        public Task FinishAsync(DictionaryAiStageWork work, string? reason, CancellationToken token) => Task.CompletedTask;
        public Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(DictionaryResolutionRequest request,
            CancellationToken token) => throw new InvalidOperationException();
        public Task<DictionaryAiStageWork?> AcquireAsync(DictionaryResolutionRequest request,
            DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadline, CancellationToken token) =>
            throw new InvalidOperationException();
        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken token = default) =>
            throw new InvalidOperationException();
    }
}
