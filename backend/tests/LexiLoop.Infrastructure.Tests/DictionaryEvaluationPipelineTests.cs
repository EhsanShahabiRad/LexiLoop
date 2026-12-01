using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryEvaluationPipelineTests
{
    [Theory]
    [InlineData(1, 6, true)]
    [InlineData(4, 18, true)]
    [InlineData(5, 22, false)]
    [InlineData(16, 66, false)]
    [InlineData(17, 70, false)]
    public void OptimisticColdFanoutCannotBypassTheSharedCallWindow(int candidates, int calls, bool feasible)
    {
        var result = DictionaryEvaluationFeasibility.ColdQuery(candidates);
        Assert.Equal(calls, result.MinimumHttpCalls);
        Assert.Equal(feasible, result.Feasible);
        Assert.Equal(20, result.MaximumHttpCallsPerMinute);
        Assert.Equal(60, result.CoreDeadlineSeconds);
    }

    [Fact]
    public void SyntheticFixtureTestsStructureNotLinguisticTruth()
    {
        var reference = SyntheticEvaluationReference.Create();
        Assert.Empty(DictionaryEvaluationReferences.Validate(reference, DateTime.UtcNow));
        Assert.Equal(60, reference.Cases.Count);
        Assert.Equal(48, reference.Cases.Count(item => item.Request is not null));
        Assert.Equal(87, DictionaryEvaluationReferences.RequiredSlots().Count());
        Assert.All(reference.Evidence, item => Assert.Contains("not checked lexical evidence", item.Section));
    }

    [Fact]
    public void CompleteScoringKeepsEveryCaseInBothFullPositiveCohorts()
    {
        var reference = SyntheticEvaluationReference.Create();
        var samples = Samples(reference);
        var result = DictionaryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0);
        Assert.True(result.Passed, string.Join(",", result.Failures));
        Assert.Equal(48, result.Cohorts.Single(item => item.SnapshotId == "cold").RequiredCases);
        Assert.Equal(48, result.Cohorts.Single(item => item.SnapshotId == "preloaded_usable").RequiredCases);
        Assert.All(result.Cohorts, item => Assert.All(item.Metrics.Values, metric => Assert.Equal(100m, metric.PrecisionPercent)));
    }

    [Theory]
    [InlineData("sense_translation_pairs")]
    [InlineData("classification_principal_parts")]
    [InlineData("active_paradigm_applicability")]
    [InlineData("valency")]
    [InlineData("ipa")]
    [InlineData("relations")]
    public void MissingScopedEvidenceCannotBeHiddenByFreezeMetadata(string dimension)
    {
        var reference = SyntheticEvaluationReference.Create();
        var first = reference.Lexemes[0];
        var evidence = first.Evidence.ToDictionary(item => item.Key, item => item.Value);
        evidence[dimension] = [];
        reference = reference with { Lexemes = [first with { Evidence = evidence }, .. reference.Lexemes.Skip(1)] };
        Assert.Contains(DictionaryEvaluationReferences.Validate(reference, DateTime.UtcNow),
            item => item.Contains("/" + dimension + "/evidence"));
    }

    [Fact]
    public void MissingSlotsAndSnapshotProofsBlockFreezing()
    {
        var reference = SyntheticEvaluationReference.Create();
        var first = reference.Lexemes[0];
        var grammar = first.Grammar with { ActiveParadigms = first.Grammar.ActiveParadigms.Skip(1).ToArray() };
        reference = reference with { Lexemes = [first with { Grammar = grammar }, .. reference.Lexemes.Skip(1)], SnapshotProofs = [] };
        var gaps = DictionaryEvaluationReferences.Validate(reference, DateTime.UtcNow);
        Assert.Contains(gaps, item => item.Contains("/slot/"));
        Assert.Contains(gaps, item => item.StartsWith("snapshot/"));
    }

    [Fact]
    public void RequiredHomographAlternativesAndMoegenOwnershipCannotBeDropped()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D23");
        var changed = test with { RequiredLexemes = test.RequiredLexemes.Take(1).ToArray() };
        reference = reference with { Cases = reference.Cases.Select(item => item.Id == test.Id ? changed : item).ToArray() };
        Assert.Contains(DictionaryEvaluationReferences.Validate(reference, DateTime.UtcNow),
            item => item.StartsWith("case/D23/required_ambiguity/"));
        var wish = reference.Cases.Single(item => item.Id == "G12");
        reference = reference with { Cases = reference.Cases.Select(item => item.Id == wish.Id
            ? wish with { RequiredLexemes = [reference.Lexemes[0].Id] } : item).ToArray() };
        Assert.Contains("case/G12/moegen_owner", DictionaryEvaluationReferences.Validate(reference, DateTime.UtcNow));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown")]
    [InlineData("future")]
    [InlineData("provider_truth")]
    public void InvalidJsonOrProvenanceNeverBecomesAReadyReference(string failure)
    {
        var reference = SyntheticEvaluationReference.Create();
        var text = JsonSerializer.Serialize(reference, DictionaryEvaluationReferences.Json);
        if (failure == "duplicate") text = text.Insert(1, "\"status\":\"forged\",");
        if (failure == "unknown") text = text.Insert(1, "\"unexpected\":true,");
        if (failure == "future") text = JsonSerializer.Serialize(reference with { FrozenAtUtc = DateTime.UtcNow.AddDays(1) },
            DictionaryEvaluationReferences.Json);
        if (failure == "provider_truth") text = JsonSerializer.Serialize(reference with { ProviderOutputUsedAsReference = true },
            DictionaryEvaluationReferences.Json);
        Assert.False(DictionaryEvaluationReferences.Read(text, DateTime.UtcNow).Ready);
    }

    [Fact]
    public void MissingCasesRemainInTheFullDenominatorAndNeverPassByCohortAveraging()
    {
        var reference = SyntheticEvaluationReference.Create();
        var samples = Samples(reference).Where(item => item.SnapshotId != "cold" || item.CaseId != "D01").ToArray();
        var result = DictionaryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0);
        var cold = result.Cohorts.Single(item => item.SnapshotId == "cold");
        Assert.False(result.Passed);
        Assert.Equal(48, cold.RequiredCases);
        Assert.Equal(47, cold.Usable);
        Assert.Contains("incomplete_cohort", cold.Failures);
        Assert.True(cold.Metrics["candidate_set"].MissingRequiredFacts > 0);
    }

    [Fact]
    public void DuplicateAndForeignOwnersAreFalsePositives()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var owner = SyntheticEvaluationReference.Observed(reference.Lexemes.Single(item => item.Id == test.RequiredLexemes[0]));
        var result = SyntheticEvaluationReference.Score(reference, test, "cold",
            [owner, owner, owner with { VariantCode = "inseparable_stem_stress" }]);
        Assert.Equal(2, result.Metrics["candidate_set"].IncorrectPredictions);
        Assert.False(result.Usable);
    }

    [Fact]
    public void AmbiguousSenseMatchingAbstainsInsteadOfInventingSemanticAgreement()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var owner = reference.Lexemes.Single(item => item.Id == test.RequiredLexemes[0]);
        var observed = SyntheticEvaluationReference.Observed(owner);
        var mixed = observed.Senses[0] with { Definition = "unmatched definition",
            EnglishTranslations = [owner.Senses[0].EnglishAliases[0], owner.Senses[1].EnglishAliases[0]] };
        var result = SyntheticEvaluationReference.Score(reference, test, "cold",
            [observed with { Senses = [mixed] }]);
        Assert.Equal(0, result.Metrics["sense_translation_pairs"].CorrectPredictions);
        Assert.Equal(2, result.Metrics["sense_translation_pairs"].MissingRequiredFacts);
        Assert.Equal(2, result.Metrics["sense_translation_pairs"].IncorrectPredictions);
    }

    [Fact]
    public void TranslationPrecisionCountsIndividualPairsWithoutInflatingCommonSenseCoverage()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D01");
        var owner = reference.Lexemes.Single(item => item.Id == test.RequiredLexemes[0]);
        var observed = SyntheticEvaluationReference.Observed(owner);
        var sense = observed.Senses[0] with { EnglishTranslations = ["go", "walk", "unverified"] };
        var score = SyntheticEvaluationReference.Score(reference, test, "cold", [observed with { Senses = [sense] }]);
        Assert.Equal(2, score.Metrics["sense_translation_pairs"].CorrectPredictions);
        Assert.Equal(1, score.Metrics["sense_translation_pairs"].IncorrectPredictions);
        Assert.Equal(1, score.Metrics["sense_translation_pairs"].MatchedRequiredFacts);
        Assert.Equal(2, score.Metrics["sense_translation_pairs"].RequiredFacts);
    }

    [Fact]
    public void CompleteClaimsAreCheckedOnlyForTheDeclaringOwnerAndDimension()
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == "D23");
        var observed = test.RequiredLexemes.Select(id => SyntheticEvaluationReference.Observed(
            reference.Lexemes.Single(item => item.Id == id))).ToArray();
        observed[0] = observed[0] with { CompleteDimensions = ["ipa"] };
        observed[1] = observed[1] with { Ipa = [] };
        var result = SyntheticEvaluationReference.Score(reference, test, "cold", observed);
        Assert.True(result.CompleteClaimsValid);
        observed[0] = observed[0] with { Ipa = ["[b]"] };
        Assert.False(SyntheticEvaluationReference.Score(reference, test, "cold", observed).CompleteClaimsValid);
    }

    [Fact]
    public void FreshAssessmentCallsSafetyFailuresAndUnknownBillingStopAcceptance()
    {
        var reference = SyntheticEvaluationReference.Create();
        var samples = Samples(reference);
        var selected = samples.FindIndex(item => item.SnapshotId == "preloaded_assessment_fresh");
        samples[selected] = samples[selected] with { SafetyFailures = 1 };
        var result = DictionaryEvaluationScorer.Aggregate(reference, 1, samples, 12, 0);
        Assert.False(result.Passed);
        Assert.Contains("safety_failure", result.Failures);
        Assert.False(DictionaryEvaluationScorer.Aggregate(reference, 1, Samples(reference), 11, 0).Passed);
    }

    private static List<DictionaryEvaluationSample> Samples(DictionaryEvaluationReference reference) =>
        reference.Cases.Where(item => item.Request is not null)
            .SelectMany(test => test.SnapshotIds.Select(snapshot => SyntheticEvaluationReference.Score(reference, test, snapshot))).ToList();
}

