using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryReferenceMetricsTests
{
    [Fact]
    public void MissingAnswersStayInTheRequiredDenominator()
    {
        var result = DictionaryReferenceMetrics.Compare(
            [Fact("gehen/lemma", "gehen"), Fact("gehen/auxiliary", "sein")],
            [new("gehen/lemma", "gehen")]);
        Assert.Equal(100, result.PrecisionPercent);
        Assert.Equal(50, result.CoveragePercent);
        Assert.Equal(2, result.RequiredFacts);
        Assert.Equal(1, result.MissingRequiredFacts);
        Assert.False(result.StructurallyComplete);
    }

    [Fact]
    public void WrongDuplicateAndForeignOwnerPredictionsAreFalsePositives()
    {
        var result = DictionaryReferenceMetrics.Compare([Fact("gehen/lemma", "gehen")],
            [new("gehen/lemma", "gehen"), new("gehen/lemma", "gehen"),
             new("gehen/lemma", "fahren"), new("machen/lemma", "gehen")]);
        Assert.Equal(1, result.CorrectPredictions);
        Assert.Equal(3, result.IncorrectPredictions);
        Assert.Equal(25, result.PrecisionPercent);
        Assert.Equal(100, result.CoveragePercent);
    }

    [Fact]
    public void OnlyExplicitAliasesAndNfcNormalizationAreAccepted()
    {
        var result = DictionaryReferenceMetrics.Compare(
            [new("mögen/wish/en", ["would like", "wish"], ["checked_claim"]),
             Fact("überführen/lemma", "überführen")],
            [new("mögen/wish/en", "wish"), new("u\u0308berführen/lemma", "u\u0308berführen")]);
        Assert.Equal(100, result.PrecisionPercent);
        Assert.Equal(100, result.CoveragePercent);
    }

    [Theory]
    [InlineData("uberführen")]
    [InlineData("Überführen")]
    [InlineData(" überführen")]
    public void SpellingSimilarityCaseFoldingAndWhitespaceDoNotInventAliases(string actual)
    {
        var result = DictionaryReferenceMetrics.Compare([Fact("lemma", "überführen")], [new("lemma", actual)]);
        Assert.Equal(0, result.PrecisionPercent);
        Assert.Equal(0, result.CoveragePercent);
        Assert.False(result.StructurallyComplete);
    }

    [Fact]
    public void IpaStressDifferencesAreNotErased()
    {
        var result = DictionaryReferenceMetrics.Compare([Fact("variant/ipa", "[ˈyːbɐˌfyːʁən]")],
            [new("variant/ipa", "[yːbɐˈfyːʁən]")]);
        Assert.Equal(0, result.CorrectPredictions);
        Assert.Equal(1, result.MissingRequiredFacts);
    }

    [Fact]
    public void EmptyObservationsAreNotPerfectPrecisionOrCompleteStructure()
    {
        var result = DictionaryReferenceMetrics.Compare([Fact("sense/relations", "assessed_empty")], []);
        Assert.Equal(0, result.PrecisionPercent);
        Assert.Equal(0, result.CoveragePercent);
        Assert.False(result.StructurallyComplete);
    }

    [Fact]
    public void AssessedEmptyAndNotApplicableRequireExplicitExpectedAndObservedFacts()
    {
        var result = DictionaryReferenceMetrics.Compare(
            [Fact("sense/antonyms", "assessed_empty"), Fact("sense/imperative", "not_applicable")],
            [new("sense/antonyms", "assessed_empty"), new("sense/imperative", "not_applicable")]);
        Assert.Equal(100, result.CoveragePercent);
        Assert.True(result.StructurallyComplete);
    }

    [Fact]
    public void EmptyUnprovenDuplicateOrOptionalOnlyReferencesAreRejected()
    {
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.Compare([], []));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.Compare([new("key", [], ["claim"])], []));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.Compare([new("key", ["value"], [])], []));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.Compare([Fact("key", "x"), Fact("key", "y")], []));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.Compare([new("key", ["value"], ["claim"], false)], []));
    }

    [Fact]
    public void OptionalFactsCannotShrinkRequiredCoverage()
    {
        var result = DictionaryReferenceMetrics.Compare(
            [Fact("required", "value"), new("optional", ["other"], ["claim"], false)],
            [new("optional", "other")]);
        Assert.Equal(1, result.RequiredFacts);
        Assert.Equal(0, result.MatchedRequiredFacts);
        Assert.Equal(100, result.PrecisionPercent);
        Assert.Equal(0, result.CoveragePercent);
    }

    [Theory]
    [InlineData(45, 48, 95, false)]
    [InlineData(46, 48, 95, true)]
    [InlineData(97, 100, 98, false)]
    [InlineData(98, 100, 98, true)]
    [InlineData(9799, 10000, 98, false)]
    public void ThresholdComparisonNeverRoundsFailuresIntoPasses(int correct, int total, int threshold, bool passes) =>
        Assert.Equal(passes, DictionaryReferenceMetrics.MeetsPercent(correct, total, threshold));

    [Fact]
    public void EmptyDenominatorsAreRejectedInsteadOfReportingPerfectRatios() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DictionaryReferenceMetrics.MeetsPercent(0, 0, 95));

    [Fact]
    public void P95UsesNearestRankOverTheProvidedCompletePopulation()
    {
        var values = Enumerable.Range(1, 48).Select(value => (decimal)value).ToArray();
        Assert.Equal(46, DictionaryReferenceMetrics.NearestRankP95(values));
        Assert.Equal(7, DictionaryReferenceMetrics.NearestRankP95([7]));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.NearestRankP95([]));
        Assert.Throws<ArgumentException>(() => DictionaryReferenceMetrics.NearestRankP95([-1]));
    }

    private static DictionaryReferenceFact Fact(string key, string value) => new(key, [value], ["checked_claim"]);
}
