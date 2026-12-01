using System.Text;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryReferenceFact(string Key, IReadOnlyList<string> AllowedValues,
    IReadOnlyList<string> EvidenceClaimIds, bool Required = true);

public sealed record DictionaryObservedFact(string Key, string Value);

public sealed record DictionaryReferenceMetricResult(int CorrectPredictions, int IncorrectPredictions,
    int MatchedRequiredFacts, int RequiredFacts, int MissingRequiredFacts)
{
    public int Predictions => CorrectPredictions + IncorrectPredictions;
    public decimal PrecisionPercent => Predictions == 0 ? 0 : 100m * CorrectPredictions / Predictions;
    public decimal CoveragePercent => 100m * MatchedRequiredFacts / RequiredFacts;
    public bool StructurallyComplete => MissingRequiredFacts == 0;
}

public static class DictionaryReferenceMetrics
{
    public static DictionaryReferenceMetricResult Compare(
        IReadOnlyList<DictionaryReferenceFact> reference,
        IReadOnlyList<DictionaryObservedFact> observed)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(observed);
        if (reference.Count is 0 or > 20_000 || observed.Count > 20_000)
            throw new ArgumentException("Expected answers and observations must be bounded; empty reference is not assessed-empty.");

        var expected = new Dictionary<string, DictionaryReferenceFact>(StringComparer.Ordinal);
        foreach (var fact in reference)
        {
            ArgumentNullException.ThrowIfNull(fact);
            if (string.IsNullOrWhiteSpace(fact.Key) || fact.AllowedValues is null
                || fact.AllowedValues.Count == 0 || fact.AllowedValues.Any(string.IsNullOrWhiteSpace)
                || fact.EvidenceClaimIds is null || fact.EvidenceClaimIds.Count == 0
                || fact.EvidenceClaimIds.Any(string.IsNullOrWhiteSpace)
                || !expected.TryAdd(Normalize(fact.Key), fact))
                throw new ArgumentException("Reference facts need unique keys, explicit accepted values and evidence identifiers.");
        }
        var required = reference.Count(fact => fact.Required);
        if (required == 0) throw new ArgumentException("Required reference denominators cannot be empty.");

        var matched = new HashSet<string>(StringComparer.Ordinal);
        var correct = 0;
        var incorrect = 0;
        foreach (var fact in observed)
        {
            if (fact is null || string.IsNullOrWhiteSpace(fact.Key) || string.IsNullOrWhiteSpace(fact.Value))
            {
                incorrect++;
                continue;
            }
            var key = Normalize(fact.Key);
            if (expected.TryGetValue(key, out var answer)
                && answer.AllowedValues.Any(value => Normalize(value) == Normalize(fact.Value))
                && matched.Add(key))
                correct++;
            else incorrect++;
        }
        var matchedRequired = matched.Count(key => expected[key].Required);
        return new(correct, incorrect, matchedRequired, required, required - matchedRequired);
    }

    public static bool MeetsPercent(int numerator, int denominator, decimal requiredPercent)
    {
        if (denominator <= 0 || numerator < 0 || numerator > denominator
            || requiredPercent is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(denominator));
        return 100m * numerator >= requiredPercent * denominator;
    }

    public static decimal NearestRankP95(IReadOnlyList<decimal> seconds)
    {
        ArgumentNullException.ThrowIfNull(seconds);
        if (seconds.Count == 0 || seconds.Any(value => value < 0))
            throw new ArgumentException("P95 needs a nonempty complete set of nonnegative observations.");
        var ordered = seconds.Order().ToArray();
        return ordered[(int)decimal.Ceiling(0.95m * ordered.Length) - 1];
    }

    private static string Normalize(string value) => value.Normalize(NormalizationForm.FormC);
}
