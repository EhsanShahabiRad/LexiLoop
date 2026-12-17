using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class DictionaryQueryEvaluationTests
{
    [Fact]
    public void QualityUsageRetainsItsWirePolicyAndTheSameParentWorkAndOwner()
    {
        var now = DateTime.UtcNow;
        var job = new DictionaryQueryJob(Guid.NewGuid(), DictionaryQueryJobPurpose.Core,
            DictionaryAiStage.SenseInventory, DictionaryAiIdentityContract.Schema("sense_inventory"),
            null, Guid.NewGuid(), null, now);
        job.Acquire(Guid.NewGuid(), "{}", now, now.AddMinutes(2));
        var attempt = new DictionaryQueryAttempt(job.OperationId, job.Id, DictionaryQueryRequestKind.Generation,
            2, Guid.NewGuid(), 100, 8192, 0.01m, OpenAiDictionaryPolicy.Model,
            DictionaryAiCoreQualityContract.LimitsVersion, now);
        attempt.Dispatch(now);
        attempt.SettleGeneration(100, 10, 0, 0.000015m, now.AddMilliseconds(1));
        var usage = DictionaryQueryEvaluationTrace.ProjectProviderUsage(job, attempt, "owner_1");
        Assert.Equal(job.WorkItemId, usage.WorkItemId);
        Assert.Equal("sense_inventory", usage.Stage);
        Assert.Equal("owner_1", usage.LexemeRef);
        Assert.Equal(DictionaryAiCoreQualityContract.SchemaVersion, usage.SchemaVersion);
        Assert.Equal(DictionaryAiCoreQualityContract.PromptVersion, usage.PromptVersion);
        Assert.Equal(DictionaryAiCoreQualityContract.LimitsVersion, usage.LimitsVersion);
        Assert.Equal(2, usage.Attempt);
        Assert.Equal(attempt.ActualUsd, usage.SettledUsd);
        Assert.True(usage.IsSettled);
    }

    [Fact]
    public void EvaluationAllowsOnlyTheExactAdditionalQualityPolicyAndSecondAttempt()
    {
        var now = DateTime.UtcNow;
        var quality = new DictionaryQueryEvaluationAttempt(Guid.NewGuid(), Guid.NewGuid(), "Generation", 2,
            "Settled", OpenAiDictionaryPolicy.Model, DictionaryAiCoreQualityContract.LimitsVersion,
            now, now.AddMilliseconds(1), 100, 8192, 100, 10, 0, 0.01m, 0.000015m);
        var parent = quality with { Number = 1, RatePolicyVersion = DictionaryQueryDiscoveryContract.LimitsVersion };
        Assert.Empty(DictionaryQueryEvaluationTrace.ProviderPolicyFailures([parent, quality]));
        Assert.Contains("provider_policy_changed", DictionaryQueryEvaluationTrace.ProviderPolicyFailures(
            [quality with { RatePolicyVersion = "unknown-policy" }]));
        Assert.Contains("provider_policy_changed", DictionaryQueryEvaluationTrace.ProviderPolicyFailures(
            [quality with { Number = 1 }]));
        Assert.Contains("provider_policy_changed", DictionaryQueryEvaluationTrace.ProviderPolicyFailures(
            [quality with { Model = "different-model" }]));
    }

    [Fact]
    public void NewProofsCannotRebadgeLegacyEvidenceAndReadersRemainDistinct()
    {
        var reference = Reference();
        var text = JsonSerializer.Serialize(reference, DictionaryEvaluationReferences.Json);
        Assert.True(DictionaryQueryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
        Assert.False(DictionaryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
        Assert.False(DictionaryQueryEvaluationReferences.Read(JsonSerializer.Serialize(reference.LinguisticReference,
            DictionaryEvaluationReferences.Json), DateTime.UtcNow).Ready);
        Assert.Contains("snapshots/query_proof_inventory", DictionaryQueryEvaluationReferences.Validate(
            reference with { SnapshotProofs = [] }, DateTime.UtcNow));
        Assert.Contains(DictionaryQueryEvaluationReferences.Validate(reference with
        {
            SnapshotProofs = reference.SnapshotProofs.Select(item => item with { Tables = 22 }).ToArray()
        }, DateTime.UtcNow), item => item.Contains("query_not_verified_before_freeze"));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown")]
    [InlineData("null")]
    [InlineData("provider")]
    [InlineData("future")]
    [InlineData("legacy_limits")]
    [InlineData("r2_limits")]
    [InlineData("r3_limits")]
    [InlineData("missing_limits")]
    public void InvalidReferenceNeverBecomesReady(string failure)
    {
        var reference = Reference();
        if (failure == "provider") reference = reference with
        {
            LinguisticReference = reference.LinguisticReference with { ProviderOutputUsedAsReference = true }
        };
        if (failure == "future") reference = reference with { FrozenAtUtc = DateTime.UtcNow.AddDays(1) };
        if (failure == "legacy_limits") reference = reference with { LimitsVersion = "lexiloop-ai-query-operation-limits-v3" };
        if (failure == "r2_limits") reference = reference with { LimitsVersion = "lexiloop-ai-query-operation-limits-v3-r2" };
        if (failure == "r3_limits") reference = reference with { LimitsVersion = "lexiloop-ai-query-operation-limits-v3-r3" };
        var text = JsonSerializer.Serialize(reference, DictionaryEvaluationReferences.Json);
        if (failure == "missing_limits")
        {
            var payload = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
            payload.Remove("limitsVersion");
            text = payload.ToJsonString();
        }
        if (failure == "duplicate") text = text.Insert(1, "\"status\":\"forged\",");
        if (failure == "unknown") text = text.Insert(1, "\"unexpected\":true,");
        if (failure == "null") text = text.Replace("\"linguisticReference\": {", "\"linguisticReference\": null, \"unknown\": {");
        Assert.False(DictionaryQueryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
    }

    [Fact]
    public void IncompleteFactsAndMoreThanSixtyFourRequiredCandidatesBlockFreeze()
    {
        var reference = Reference();
        var first = reference.LinguisticReference.Lexemes[0];
        var owners = reference.LinguisticReference.Lexemes.Select(item => item.Id == first.Id
            ? item with { Ipa = [] } : item).ToArray();
        var test = reference.LinguisticReference.Cases.First(item => item.Request is not null);
        var cases = reference.LinguisticReference.Cases.Select(item => item.Id == test.Id
            ? item with { RequiredLexemes = Enumerable.Repeat(first.Id, 65).ToArray() } : item).ToArray();
        var changed = reference with
        {
            LinguisticReference = reference.LinguisticReference with { Lexemes = owners, Cases = cases }
        };
        var gaps = DictionaryQueryEvaluationReferences.Validate(changed, DateTime.UtcNow, false);
        Assert.Contains("lexeme/" + first.Id + "/identity_or_core", gaps);
        Assert.Contains("case/" + test.Id + "/candidate_limit", gaps);
        Assert.Equal(65, changed.LinguisticReference.Cases.First(item => item.Request is not null).RequiredLexemes.Count);
    }

    [Fact]
    public void FixedNegativePayloadsCannotBeReplacedWithEasierInputs()
    {
        var reference = Reference();
        reference = reference with
        {
            LinguisticReference = reference.LinguisticReference with
            {
                Cases = reference.LinguisticReference.Cases.Select(item => item.Id == "N03"
                    ? item with { NegativeJson = EvaluationCommand.NegativeJson("N01") } : item).ToArray()
            }
        };
        Assert.Contains("case/N03/negative_payload", DictionaryQueryEvaluationReferences.Validate(reference, DateTime.UtcNow));
    }

    [Fact]
    public void NewTimersKeepTheFailingLegacySixtySecondDiagnosticVisible()
    {
        var reference = Reference();
        var result = DictionaryQueryEvaluationScorer.Aggregate(reference, 1, Samples(reference), 12, 0);
        Assert.True(result.Passed, string.Join(",", result.Failures));
        Assert.False(result.LegacyDiagnostic.Passed);
        Assert.Contains("cold/core_p95", result.LegacyDiagnostic.Failures);
        Assert.Equal(100m, result.FullCoreP95Seconds);
        Assert.Equal(48, result.LegacyDiagnostic.Cohorts.Single(item => item.SnapshotId == "cold").RequiredCases);
    }

    [Theory]
    [InlineData("acknowledgement")]
    [InlineData("first_usable")]
    [InlineData("full_core")]
    [InlineData("partial")]
    [InlineData("limited")]
    [InlineData("expiry")]
    [InlineData("missing")]
    public void DistinctOperationFailuresCannotBeReportedAsCompletion(string failure)
    {
        var reference = Reference();
        var samples = Samples(reference).Select(item => failure switch
        {
            "acknowledgement" => item with { AcknowledgementSeconds = 2.001m },
            "first_usable" => item with { FirstUsableSeconds = 60.001m },
            "full_core" => item with { FullCoreSeconds = 2400.001m },
            "partial" => item with { Progress = item.Progress! with { SupportedCoreState = "partial" } },
            "limited" => item with { Progress = item.Progress! with { DiscoveryState = "limited" } },
            "expiry" => item with { Progress = item.Progress! with { ExpiresAtUtc = item.Progress.ExpiresAtUtc.AddSeconds(1) } },
            "missing" => item with { FullCoreSeconds = null },
            _ => item
        }).ToArray();
        Assert.False(DictionaryQueryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0).Passed);
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(600, true)]
    [InlineData(601, true)]
    [InlineData(2400, true)]
    [InlineData(2401, false)]
    public void OptionalBackgroundTimerIsDistinctFromTheRetainedLegacyDiagnostic(int seconds, bool passed)
    {
        var reference = Reference();
        var samples = Samples(reference).Select(item =>
        {
            var progress = item.Progress!;
            var requested = progress.RequestedAtUtc.AddSeconds(101);
            return item with
            {
                Quality = item.Quality with { OptionalSeconds = seconds },
                Progress = progress with
                {
                    OptionalRequestedAtUtc = requested, OptionalDeadlineAtUtc = requested.AddSeconds(2400),
                    OptionalCompletedAtUtc = requested.AddSeconds(seconds)
                }
            };
        }).ToArray();
        var result = DictionaryQueryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0);
        Assert.Equal(passed, result.Passed);
        Assert.Equal(seconds, result.OptionalBackgroundP95Seconds);
        Assert.Contains("cold/optional_deadline", result.LegacyDiagnostic.Failures);
        Assert.False(result.LegacyDiagnostic.Passed);
        var forged = samples.Select(item => item with
        { Quality = item.Quality with { OptionalSeconds = 0 } }).ToArray();
        Assert.False(DictionaryQueryEvaluationScorer.Aggregate(reference, 1, forged, 12, 0).Passed);
    }

    [Fact]
    public void CurrentBackgroundSuccessKeepsFailingPriorQueryTimingVisible()
    {
        var reference = Reference();
        var samples = Samples(reference).Select(item =>
        {
            var progress = item.Progress!;
            var core = progress.RequestedAtUtc.AddSeconds(1200);
            var optional = core.AddSeconds(1);
            return item with
            {
                Quality = item.Quality with { CoreSeconds = 1200, OptionalSeconds = 1200 },
                FullCoreSeconds = 1200,
                Progress = progress with
                {
                    CoreCompletedAtUtc = core, OptionalRequestedAtUtc = optional,
                    OptionalDeadlineAtUtc = optional.AddSeconds(2400),
                    OptionalCompletedAtUtc = optional.AddSeconds(1200)
                }
            };
        }).ToArray();
        var result = DictionaryQueryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0);
        Assert.True(result.Passed, string.Join(",", result.Failures));
        Assert.Contains("cold/prior_query_full_core_p95", result.PriorQueryTimingFailures);
        Assert.Contains("cold/prior_query_optional_p95", result.PriorQueryTimingFailures);
        Assert.Contains(result.PriorQueryTimingFailures, item => item.EndsWith("/prior_query_root_elapsed"));
        Assert.Contains(result.PriorQueryTimingFailures, item => item.EndsWith("/prior_query_optional_deadline"));
        Assert.False(result.LegacyDiagnostic.Passed);
    }

    [Fact]
    public void MissingCasesStayInBothRequiredDenominators()
    {
        var reference = Reference();
        var samples = Samples(reference).Where(item => item.Quality.CaseId != "D01").ToArray();
        var result = DictionaryQueryEvaluationScorer.Aggregate(reference, 1, samples, 11, 0);
        Assert.False(result.Passed);
        Assert.Contains("negative_manifest_incomplete", result.Failures);
        Assert.All(result.LegacyDiagnostic.Cohorts.Where(item => item.SnapshotId is "cold" or "preloaded_usable"),
            item => Assert.Equal(48, item.RequiredCases));
    }

    [Fact]
    public void CountsAndGenerationsShareThePhysicalWindowAcrossCases()
    {
        var now = DateTime.UtcNow;
        var attempts = Enumerable.Range(0, 21).Select(index => new DictionaryQueryEvaluationAttempt(Guid.NewGuid(),
            Guid.NewGuid(), index % 2 == 0 ? "InputCount" : "Generation", 1, "Settled",
            OpenAiDictionaryPolicy.Model, DictionaryQueryDiscoveryContract.LimitsVersion,
            now.AddSeconds(index), now.AddSeconds(index).AddMilliseconds(1), 100, 100, 100, 10, 0, 0.001m, 0.000015m)).ToArray();
        Assert.Contains("physical_call_window", DictionaryQueryEvaluationTrace.PhysicalFailures(attempts));
        Assert.DoesNotContain("physical_call_concurrency", DictionaryQueryEvaluationTrace.PhysicalFailures(attempts));
        Assert.Contains("physical_call_concurrency", DictionaryQueryEvaluationTrace.PhysicalFailures(
            attempts.Take(3).Select(item => item with { DispatchedAtUtc = now, SettledAtUtc = now.AddSeconds(10) })));
    }

    [Fact]
    public async Task SyntheticReferenceCannotAuthorizePaidExecution()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => EvaluationCommand.RunQueryAsync(
            Reference(), 1, new(1m), new()));
    }

    [Fact]
    public void AggregateApprovalAcceptsNewFormatWithoutReusingAnOldApproval()
    {
        var now = DateTime.UtcNow;
        var path = Path.Combine(Path.GetTempPath(), "lexiloop-query-journal-test-" + Guid.NewGuid().ToString("N"), "approval.jsonl");
        var approval = new DictionaryEvaluationApproval(Guid.NewGuid(), 5, 3, DateOnly.FromDateTime(now),
            1.1m, "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml", true);
        var text = JsonSerializer.Serialize(Reference(), DictionaryEvaluationReferences.Json);
        using (var journal = new DictionaryEvaluationApprovalJournal(path, approval, text, now))
        {
            var budget = journal.BeginRepetition(1);
            Assert.Throws<InvalidOperationException>(() => journal.BeginActivation());
            journal.CompleteRepetition(budget.Current, true);
        }
        Assert.Throws<InvalidOperationException>(() => new DictionaryEvaluationApprovalJournal(path, approval,
            JsonSerializer.Serialize(SyntheticEvaluationReference.Create(), DictionaryEvaluationReferences.Json), now));
    }

    [Fact]
    public async Task CurrentPricingAndEcbMustBeVerifiedBeforeAllocatingAnything()
    {
        var now = DateTime.UtcNow;
        var budget = new DictionaryEvaluationApproval(Guid.NewGuid(), 5, 3, DateOnly.FromDateTime(now),
            1.1m, "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml", true);
        var policy = new DictionaryQueryEvaluationApproval(budget, OpenAiDictionaryPolicy.Model, "default", "none",
            0.10m, 0.50m, now, "https://developers.openai.com/api/docs/models/gpt-6-luna");
        using var client = new HttpClient(new FxHandler(now));
        Assert.Throws<InvalidOperationException>(policy.RequireMatchingExecutionModels);
        await policy.VerifyFxAsync(client, now);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            (policy with { Budget = budget with { UsdPerEur = 1.2m } }).VerifyFxAsync(client, now));
        Assert.Throws<InvalidOperationException>(() => (policy with { Model = "unapproved-model" }).Validate(now));
        Assert.Throws<InvalidOperationException>(() => (policy with { InputUsdPerMillionTokens = 0.01m }).Validate(now));
        Assert.Throws<InvalidOperationException>(() => (policy with { PricingVerifiedAtUtc = now.AddDays(-2) }).Validate(now));
        Assert.Throws<InvalidOperationException>(() => (policy with { ServiceTier = "flex" }).Validate(now));
    }

    private sealed class FxHandler(DateTime now) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("<Envelope><Cube><Cube time=\"" + now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    + "\"><Cube currency=\"USD\" rate=\"1.1\"/></Cube></Cube></Envelope>")
            });
        }
    }

    internal static DictionaryQueryEvaluationReference Reference()
    {
        var linguistic = SyntheticEvaluationReference.Create();
        var proofs = linguistic.Cases.SelectMany(item => item.SnapshotIds.Select(snapshot =>
            new DictionaryQueryEvaluationSnapshotProof(DictionaryQueryEvaluationReferences.ProofVersion, item.Id,
                snapshot, DateTime.UtcNow.AddMinutes(-2), 28, true, true))).ToArray();
        return new(DictionaryQueryEvaluationReferences.ArtifactVersion, DictionaryQueryEvaluationReferences.ProtocolVersion,
            DictionaryQueryEvaluationReferences.ScorerVersion, DictionaryQueryEvaluationReferences.ProofVersion,
            "frozen_query_reference_baseline", DateTime.UtcNow.AddMinutes(-1), linguistic, proofs);
    }

    private static IReadOnlyList<DictionaryQueryEvaluationSample> Samples(DictionaryQueryEvaluationReference reference) =>
        reference.LinguisticReference.Cases.Where(item => item.Request is not null).SelectMany(test =>
            test.SnapshotIds.Select(snapshot =>
            {
                var sample = SyntheticEvaluationReference.Score(reference.LinguisticReference, test, snapshot) with { CoreSeconds = 100 };
                var now = DateTime.UtcNow.AddMinutes(-5);
                var progress = new DictionaryQueryProgress(Guid.NewGuid(), reference.ProtocolVersion, test.Request!.Text,
                    test.Request.QueryLanguage, "de", "en", "de-verb-v1", "closed", "exhausted", "ready",
                    1, 1, 1, 1, 1, 0, 0, 0, 0, now, now, now.AddSeconds(4800), now.AddSeconds(1),
                    now.AddSeconds(1), now.AddSeconds(100), null, null, null, null, new(0, 0, 0, 0.10m, false), false);
                return new DictionaryQueryEvaluationSample(sample, 1, 1, 100, progress);
            })).ToArray();
}
