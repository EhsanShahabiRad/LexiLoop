namespace LexiLoop.Research.Evaluation;

public static class BenchmarkValidation
{
    public static void Plan(BenchmarkPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Version != BenchmarkProtocol.Version || !Id(plan.Id)
            || plan.ReferenceStatus is not ("synthetic" or "draft" or "source_reviewed")
            || plan.Cases is null || plan.Snapshots is null || plan.Arms is null || plan.Scenarios is null
            || plan.Evidence is null || plan.Cases.Count is < 1 or > 500
            || plan.Snapshots.Count is < 1 or > 100 || plan.Evidence.Count > 20000
            || plan.Repetitions is < 1 or > 20 || plan.RepeatedRequests is < 1 or > 20
            || plan.ConcurrentClients is < 1 or > 32 || plan.RequestTimeoutSeconds is < 1 or > 4800
            || plan.Arms.Count is < 1 or > 3 || plan.Arms.Distinct().Count() != plan.Arms.Count
            || plan.Arms.Any(a => !BenchmarkProtocol.Arms.Contains(a))
            || plan.Scenarios.Count is < 1 or > 3 || plan.Scenarios.Distinct().Count() != plan.Scenarios.Count
            || plan.Scenarios.Any(s => s is not ("cold" or "repeated" or "concurrent")))
            throw new BenchmarkException("invalid_plan");
        if (plan.Cases.Any(c => c is null) || plan.Snapshots.Any(s => s is null) || plan.Evidence.Any(e => e is null))
            throw new BenchmarkException("invalid_plan_item");
        Unique(plan.Cases.Select(c => c.Id));
        Unique(plan.Snapshots.Select(s => s.Id));
        Unique(plan.Evidence.Select(e => e.Id));
        if (plan.Evidence.Any(e => !Text(e.Source, 2048) || !Text(e.Locator, 2048)))
            throw new BenchmarkException("invalid_evidence");
        foreach (var snapshot in plan.Snapshots)
        {
            Answer(snapshot.InitialData);
            if (snapshot.InitialData.Owners.Any(o => o.Variant == "unknown" || o.Senses.Any(s => s.Translations.Any(t => t.Definition?.Length > 512))))
                throw new BenchmarkException("invalid_snapshot");
        }
        foreach (var test in plan.Cases)
        {
            if (!Text(test.Query, 256) || test.QueryLanguage is not ("de" or "en")
                || !plan.Snapshots.Any(s => s.Id == test.SnapshotId) || test.Expected is null
                || test.Expected.Count > 20000 || test.ExpectedEmpty && test.Expected.Count != 0)
                throw new BenchmarkException("invalid_case");
            if (test.Expected.Any(f => f is null)) throw new BenchmarkException("invalid_reference_fact");
            Unique(test.Expected.Select(f => f.Id));
            foreach (var fact in test.Expected)
                if (!BenchmarkProtocol.Categories.Contains(fact.Category) || !Text(fact.Key, 512)
                    || fact.AllowedValues is null || fact.AllowedValues.Count is < 1 or > 32
                    || fact.AllowedValues.Any(v => !Text(v, 2048)) || fact.EvidenceIds is null
                    || fact.EvidenceIds.Count == 0 || fact.EvidenceIds.Any(id => !plan.Evidence.Any(e => e.Id == id)))
                    throw new BenchmarkException("invalid_reference_fact");
            if (test.Expected.Count != 0 && !test.Expected.Any(f => f.Required))
                throw new BenchmarkException("missing_required_reference");
        }
    }

    public static void Answer(BenchmarkAnswer answer)
    {
        if (answer?.Owners is null || answer.Owners.Count > 64)
            throw new BenchmarkException("invalid_answer");
        foreach (var owner in answer.Owners)
        {
            if (owner is null || !Text(owner.Lemma, 256) || owner.PartOfSpeech != "verb"
                || owner.Variant is not ("simple" or "separable_prefix_stress" or "inseparable_stem_stress" or "unknown")
                || owner.Senses is null || owner.Forms is null || owner.Senses.Count > 64 || owner.Forms.Count > 256)
                throw new BenchmarkException("invalid_owner");
            foreach (var sense in owner.Senses)
            {
                if (sense is null || sense.SourceDefinition is { } definition && !Text(definition, 2048)
                    || sense.Translations is null || sense.Translations.Count > 64)
                    throw new BenchmarkException("invalid_sense");
                foreach (var t in sense.Translations)
                    if (t is null || !Text(t.Text, 256) || t.Definition is { } d && !Text(d, 2048))
                        throw new BenchmarkException("invalid_translation");
            }
            foreach (var f in owner.Forms)
                if (f is null || !Text(f.Text, 256) || !Text(f.Type, 64)
                    || new[] { f.Mood, f.Tense, f.Person, f.Number }.Any(v => v is not null && !Text(v, 64)))
                    throw new BenchmarkException("invalid_form");
        }
    }

    public static bool Id(string? text) => text is { Length: > 0 and <= 80 }
        && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
    public static bool Text(string? text, int maximum) => !string.IsNullOrWhiteSpace(text)
        && text.Length <= maximum && !text.Any(char.IsControl);
    private static void Unique(IEnumerable<string> values)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
            if (!Id(value) || !seen.Add(value)) throw new BenchmarkException("duplicate_or_invalid_id");
    }
}
