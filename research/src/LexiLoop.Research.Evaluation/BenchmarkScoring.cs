namespace LexiLoop.Research.Evaluation;

public static class BenchmarkScoring
{
    public static IReadOnlyList<BenchmarkFact> Facts(BenchmarkAnswer answer)
    {
        BenchmarkValidation.Answer(answer);
        var facts = new List<BenchmarkFact>();
        foreach (var owner in answer.Owners)
        {
            var key = BenchmarkProtocol.Normalize(owner.Lemma) + "|" + owner.Variant;
            facts.Add(new("lemma", key, owner.Lemma));
            facts.Add(new("pos", key, owner.PartOfSpeech));
            foreach (var sense in owner.Senses)
                foreach (var translation in sense.Translations)
                {
                    facts.Add(new("translation", key, translation.Text));
                    if (translation.Definition is not null)
                        facts.Add(new("definition", key + "|" + BenchmarkProtocol.Normalize(translation.Text), translation.Definition));
                }
            foreach (var form in owner.Forms)
                facts.Add(new("form", key + "|" + string.Join('|', new[]
                    { form.Type, form.Mood, form.Tense, form.Person, form.Number }.Select(v => v ?? "")), form.Text));
        }
        return facts;
    }

    public static BenchmarkQuality? Score(BenchmarkCase test, BenchmarkAnswer answer)
    {
        var score = ScoreCore(test, answer);
        return score is null ? null : score with { Categories = test.Expected.Select(f => f.Category).Distinct().ToDictionary(c => c, c =>
        {
            var value = ScoreCore(test with { Expected = test.Expected.Where(f => f.Category == c).ToArray() }, answer)!;
            return new BenchmarkCategoryScore(value.Correct, value.Incorrect, value.Required, value.Covered, value.Missing, value.Precision, value.Coverage);
        }) };
    }

    private static BenchmarkQuality? ScoreCore(BenchmarkCase test, BenchmarkAnswer answer)
    {
        var observed = Facts(answer);
        if (test.ExpectedEmpty)
            return new(0, observed.Count, 0, 0, 0, 0, observed.Count == 0 ? null : 0, null, observed.Count == 0);
        if (test.Expected.Count == 0) return null;
        var categories = test.Expected.Select(f => f.Category).ToHashSet(StringComparer.Ordinal);
        var predictions = observed.Where(f => categories.Contains(f.Category)).ToArray();
        // Required facts are matched first. Augmenting paths preserve one-to-one matching
        // when accepted alternatives overlap; a duplicate prediction cannot claim two facts.
        var references = test.Expected.OrderByDescending(f => f.Required).ToArray();
        var assigned = Enumerable.Repeat(-1, predictions.Length).ToArray();
        bool Match(int expected, bool[] visited)
        {
            for (var i = 0; i < predictions.Length; i++)
            {
                var p = predictions[i]; var e = references[expected];
                if (visited[i] || p.Category != e.Category
                    || BenchmarkProtocol.Normalize(p.Key) != BenchmarkProtocol.Normalize(e.Key)
                    || !e.AllowedValues.Any(v => BenchmarkProtocol.Normalize(v) == BenchmarkProtocol.Normalize(p.Value))) continue;
                visited[i] = true;
                if (assigned[i] == -1 || Match(assigned[i], visited)) { assigned[i] = expected; return true; }
            }
            return false;
        }
        for (var i = 0; i < references.Length; i++) Match(i, new bool[predictions.Length]);
        var matched = assigned.Where(i => i >= 0).ToHashSet();
        var required = references.Count(r => r.Required);
        var covered = matched.Count(i => references[i].Required);
        var correct = matched.Count; var incorrect = predictions.Length - correct;
        return new(correct, incorrect, required, covered, required - covered,
            observed.Count - predictions.Length, predictions.Length == 0 ? null : (decimal)correct / predictions.Length,
            required == 0 ? null : (decimal)covered / required, incorrect == 0 && covered == required);
    }

    public static IReadOnlyList<BenchmarkAggregate> Aggregate(IReadOnlyList<BenchmarkTrial> trials) =>
        trials.GroupBy(t => (t.Arm, t.Scenario)).OrderBy(g => g.Key.Arm).ThenBy(g => g.Key.Scenario)
            .Select(g =>
            {
                var samples = g.SelectMany(t => t.Samples.Select(s => s with { Failure = s.Failure ?? t.Failure })).ToArray();
                var calls = g.SelectMany(t => t.Calls).GroupBy(c => c.Id).Select(x => x.First()).ToArray();
                var success = samples.Where(s => s.Failure is null).ToArray();
                var quality = samples.Where(s => s.Quality is not null).Select(s => s.Quality!).ToArray();
                var predicted = quality.Sum(q => q.Correct + q.Incorrect);
                var required = quality.Sum(q => q.Required);
                var cached = samples.Where(s => s.CacheHit.HasValue).ToArray();
                int? Sum(Func<BenchmarkCall, int?> value) => calls.Any(c => !value(c).HasValue)
                    ? null : calls.Sum(c => value(c)!.Value);
                var unknown = calls.Any(c => c.ActualUsd is null);
                return new BenchmarkAggregate(g.Key.Arm, g.Key.Scenario, samples.Length, success.Length,
                    samples.Count(s => s.Failure is not null), samples.Count(s => s.Failure == "cancelled"),
                    success.Length == 0 ? null : success.Average(s => s.LatencyMs),
                    Percentile(success.Select(s => s.LatencyMs), 0.5m), Percentile(success.Select(s => s.LatencyMs), 0.95m),
                    calls.Length, calls.Count(c => c.Kind == "count"), calls.Count(c => c.Kind == "generation"),
                    calls.Count(c => c.ActualUsd is null), Sum(c => c.InputTokens), Sum(c => c.OutputTokens), Sum(c => c.ReasoningTokens),
                    unknown ? null : calls.Sum(c => c.ActualUsd!.Value),
                    calls.Where(c => c.ActualUsd is null).Sum(c => c.ReservedUsd),
                    predicted == 0 ? null : (decimal)quality.Sum(q => q.Correct) / predicted,
                    required == 0 ? null : (decimal)quality.Sum(q => q.Covered) / required,
                    cached.Length == 0 ? null : (decimal)cached.Count(s => s.CacheHit == true) / cached.Length);
            }).ToArray();

    public static decimal? Percentile(IEnumerable<decimal> values, decimal percentile)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? null : sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * percentile) - 1, 0, sorted.Length - 1)];
    }
}
