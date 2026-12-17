using Ai = LexiLoop.Infrastructure.Dictionary.Ai;
using System.Text;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Research.Evaluation;

public sealed record DictionaryEvaluationObservedSense(string CanonicalId, string? Definition,
    IReadOnlyList<string> EnglishTranslations, DictionaryAiSenseValency? Valency,
    IReadOnlyList<string> Synonyms, IReadOnlyList<string> Antonyms,
    bool SynonymsAssessed, bool AntonymsAssessed)
{
    public IReadOnlyList<string> UnverifiedRelationMetadata { get; init; } = [];
}

public sealed record DictionaryEvaluationObservedLexeme(string Lemma, string PartOfSpeech,
    string EntryKind, string? VariantCode, IReadOnlyList<DictionaryEvaluationObservedSense> Senses,
    DictionaryAiGrammarProfile? Grammar, IReadOnlyList<DictionaryAiAtomicForm> AtomicForms,
    IReadOnlyList<string> Ipa, IReadOnlyList<string> CompleteDimensions);

public sealed record DictionaryEvaluationObservation(string CaseId, string SnapshotId,
    IReadOnlyList<DictionaryEvaluationObservedLexeme> Lexemes, decimal CoreSeconds, decimal OptionalSeconds,
    int ProviderCalls, int AssessmentCalls, int SafetyFailures,
    IReadOnlyList<DictionaryAiProviderUsage> Usage)
{
    public IReadOnlyList<DictionaryEvaluationJobUsage> Jobs { get; init; } = [];
}

public sealed record DictionaryEvaluationJobUsage(string Id, IReadOnlyList<DictionaryAiProviderUsage> Usage);

public sealed record DictionaryEvaluationSample(string CaseId, string SnapshotId, bool Usable,
    IReadOnlyDictionary<string, DictionaryReferenceMetricResult> Metrics, bool CompleteClaimsValid,
    decimal CoreSeconds, decimal OptionalSeconds, int SafetyFailures, int ProviderCalls, int AssessmentCalls,
    IReadOnlyList<DictionaryAiProviderUsage> Usage)
{
    public IReadOnlyList<DictionaryEvaluationJobUsage> Jobs { get; init; } = [];
}

public sealed record DictionaryEvaluationCohortResult(string SnapshotId, int Usable, int RequiredCases,
    IReadOnlyDictionary<string, DictionaryReferenceMetricResult> Metrics, decimal CoreP95Seconds,
    bool Passed, IReadOnlyList<string> Failures);

public sealed record DictionaryEvaluationRunResult(string BaselineId, int Repetition,
    IReadOnlyList<DictionaryEvaluationCohortResult> Cohorts, int NegativeCases, int SafetyFailures,
    bool Passed, IReadOnlyList<string> Failures, IReadOnlyList<DictionaryEvaluationSample> Samples);

public static class DictionaryEvaluationScorer
{
    public static DictionaryEvaluationSample Score(DictionaryEvaluationReference reference,
        DictionaryEvaluationObservation observation)
    {
        var test = reference.Cases.Single(item => item.Id == observation.CaseId && item.Request is not null);
        if (!test.SnapshotIds.Contains(observation.SnapshotId))
            throw new ArgumentException("The observation is outside its frozen snapshot plan.");
        var expected = DictionaryEvaluationReferences.Dimensions.ToDictionary(dimension => dimension,
            _ => new List<DictionaryReferenceFact>(), StringComparer.Ordinal);
        var actual = DictionaryEvaluationReferences.Dimensions.ToDictionary(dimension => dimension,
            _ => new List<DictionaryObservedFact>(), StringComparer.Ordinal);
        var correctTranslations = 0;
        var incorrectTranslations = 0;
        var correctRelations = 0;
        var incorrectRelations = 0;
        var ownerMap = reference.Lexemes.ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var id in test.AllowedLexemes)
        {
            var owner = ownerMap[id];
            Add("candidate_set", Identity(owner), ["present"], owner);
            Add("ipa", owner.Id + "/ipa", owner.Ipa, owner);
            foreach (var feature in owner.Grammar.Classification.Concat(owner.Grammar.PrincipalParts))
                Add("classification_principal_parts", owner.Id + "/feature/" + feature.Key,
                    feature.Values, owner);
            foreach (var slot in owner.Grammar.ActiveParadigms)
                Add("active_paradigm_applicability", owner.Id + "/slot/" + DictionaryEvaluationReferences.Slot(slot),
                    slot.AssessmentStatus == "not_applicable" ? ["not_applicable"] : slot.Forms, owner);
            foreach (var form in owner.AtomicForms.DistinctBy(item => item.FormText))
                Add("active_paradigm_applicability", owner.Id + "/atomic/" + form.FormText, ["present"], owner);
            foreach (var sense in owner.Senses)
            {
                Add("sense_translation_pairs", owner.Id + "/sense/" + sense.Id, ["present"], owner);
                Add("valency", owner.Id + "/sense/" + sense.Id + "/valency", [Valency(sense.Valency)], owner);
                foreach (var type in new[] { "synonym", "antonym" })
                    Add("relations", owner.Id + "/sense/" + sense.Id + "/" + type,
                        [(type == "synonym" ? sense.Synonyms : sense.Antonyms).Count == 0 ? "assessed_empty" : "assessed_nonempty"], owner);
            }
        }
        foreach (var observed in observation.Lexemes)
        {
            var identity = Identity(observed);
            var owner = test.AllowedLexemes.Select(id => ownerMap[id]).SingleOrDefault(item => Identity(item) == identity);
            actual["candidate_set"].Add(new(identity, "present"));
            if (owner is null)
            {
                incorrectTranslations += observed.Senses.Sum(item => item.EnglishTranslations.Count);
                incorrectRelations += observed.Senses.Sum(item => item.Synonyms.Count + item.Antonyms.Count
                    + (item.SynonymsAssessed && item.Synonyms.Count == 0 ? 1 : 0)
                    + (item.AntonymsAssessed && item.Antonyms.Count == 0 ? 1 : 0));
                Unknown("sense_translation_pairs", observed.Senses.Sum(item => item.EnglishTranslations.Count));
                Unknown("classification_principal_parts", (observed.Grammar?.Classification.Count ?? 0)
                    + (observed.Grammar?.PrincipalParts.Count ?? 0));
                Unknown("active_paradigm_applicability", (observed.Grammar?.ActiveParadigms.Count ?? 0) + observed.AtomicForms.Count);
                Unknown("valency", observed.Senses.Count(item => item.Valency is not null));
                Unknown("ipa", observed.Ipa.Count);
                Unknown("relations", observed.Senses.Sum(item => item.Synonyms.Count + item.Antonyms.Count
                    + (item.SynonymsAssessed ? 1 : 0) + (item.AntonymsAssessed ? 1 : 0)));
                continue;
            }
            var grammar = observed.Grammar;
            foreach (var feature in (grammar?.Classification ?? []).Concat(grammar?.PrincipalParts ?? []))
                ObserveValues("classification_principal_parts", owner.Id + "/feature/" + feature.Key,
                    feature.AssessmentStatus, feature.Values);
            foreach (var slot in grammar?.ActiveParadigms ?? [])
                ObserveValues("active_paradigm_applicability", owner.Id + "/slot/" + DictionaryEvaluationReferences.Slot(slot),
                    slot.AssessmentStatus, slot.Forms);
            foreach (var form in observed.AtomicForms)
                actual["active_paradigm_applicability"].Add(new(owner.Id + "/atomic/" + form.FormText, "present"));
            if (observed.Ipa.Count > 0)
                ObserveValues("ipa", owner.Id + "/ipa", "known", observed.Ipa);
            var matchedSenses = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sense in observed.Senses)
            {
                var definitionMatches = owner.Senses.Where(answer => Equal(answer.Definition, sense.Definition)
                    || answer.DefinitionAliases.Any(alias => Equal(alias, sense.Definition))).ToArray();
                var matches = definitionMatches.Length > 0 ? definitionMatches : owner.Senses.Where(answer =>
                    sense.EnglishTranslations.Any(text => answer.EnglishAliases.Any(alias => Equal(alias, text)))).ToArray();
                if (matches.Length != 1)
                {
                    incorrectTranslations += sense.EnglishTranslations.Count;
                    incorrectRelations += sense.Synonyms.Count + sense.Antonyms.Count
                        + (sense.SynonymsAssessed && sense.Synonyms.Count == 0 ? 1 : 0)
                        + (sense.AntonymsAssessed && sense.Antonyms.Count == 0 ? 1 : 0);
                    actual["sense_translation_pairs"].Add(new(owner.Id + "/unmatched/" + sense.CanonicalId, "abstained"));
                    actual["valency"].Add(new(owner.Id + "/unmatched/" + sense.CanonicalId, "abstained"));
                    actual["relations"].Add(new(owner.Id + "/unmatched/" + sense.CanonicalId, "abstained"));
                    continue;
                }
                var match = matches[0];
                var key = owner.Id + "/sense/" + match.Id;
                var rightTranslations = sense.EnglishTranslations.Count(text => match.EnglishAliases.Any(alias => Equal(alias, text)));
                var duplicateSense = !matchedSenses.Add(match.Id);
                correctTranslations += duplicateSense ? 0 : rightTranslations;
                incorrectTranslations += duplicateSense ? sense.EnglishTranslations.Count : sense.EnglishTranslations.Count - rightTranslations;
                if (rightTranslations > 0) actual["sense_translation_pairs"].Add(new(key, "present"));
                foreach (var text in sense.EnglishTranslations.Where(text => !match.EnglishAliases.Any(alias => Equal(alias, text))))
                    actual["sense_translation_pairs"].Add(new(key + "/unverified_translation/" + text, "abstained"));
                if (sense.Valency is not null)
                    actual["valency"].Add(new(key + "/valency", Valency(sense.Valency)));
                Relations("synonym", sense.Synonyms, match.Synonyms, sense.SynonymsAssessed);
                Relations("antonym", sense.Antonyms, match.Antonyms, sense.AntonymsAssessed);
                void Relations(string type, IReadOnlyList<string> values, IReadOnlyList<string> allowed, bool assessed)
                {
                    if (assessed)
                        actual["relations"].Add(new(key + "/" + type, values.Count == 0 ? "assessed_empty" : "assessed_nonempty"));
                    if (assessed && values.Count == 0)
                    {
                        if (allowed.Count == 0 && !duplicateSense) correctRelations++;
                        else incorrectRelations++;
                    }
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var value in values)
                        if (!duplicateSense && allowed.Any(alias => Equal(alias, value)) && seen.Add(value.Normalize(NormalizationForm.FormC))
                            && !sense.UnverifiedRelationMetadata.Contains(type + "/" + value)) correctRelations++;
                        else incorrectRelations++;
                    foreach (var value in values.Where(value => !allowed.Any(alias => Equal(alias, value))))
                        actual["relations"].Add(new(key + "/" + type + "/unverified/" + value, "abstained"));
                    foreach (var value in sense.UnverifiedRelationMetadata.Where(value => value.StartsWith(type + "/", StringComparison.Ordinal)))
                        actual["relations"].Add(new(key + "/unverified_metadata/" + value, "abstained"));
                }
            }
            void Unknown(string dimension, int count)
            {
                for (var index = 0; index < count; index++)
                    actual[dimension].Add(new("unverified_owner/" + identity + "/" + index, "abstained"));
            }
        }
        var metrics = expected.ToDictionary(item => item.Key,
            item => DictionaryReferenceMetrics.Compare(item.Value, actual[item.Key]), StringComparer.Ordinal);
        metrics["sense_translation_pairs"] = metrics["sense_translation_pairs"] with
        {
            CorrectPredictions = correctTranslations, IncorrectPredictions = incorrectTranslations
        };
        metrics["relations"] = metrics["relations"] with
        {
            CorrectPredictions = correctRelations, IncorrectPredictions = incorrectRelations
        };
        var complete = true;
        foreach (var observed in observation.Lexemes.Where(item => item.CompleteDimensions.Count > 0))
        {
            var owner = test.AllowedLexemes.Select(id => ownerMap[id]).SingleOrDefault(item => Identity(item) == Identity(observed));
            if (owner is null) { complete = false; continue; }
            foreach (var dimension in observed.CompleteDimensions)
            {
                if (!expected.TryGetValue(dimension, out var answers)) { complete = false; continue; }
                var scoped = answers.Where(item => item.Key.StartsWith(owner.Id + "/", StringComparison.Ordinal))
                    .Select(item => item with { Required = true }).ToArray();
                if (scoped.Length == 0) { complete = false; continue; }
                var checkedClaim = DictionaryReferenceMetrics.Compare(scoped, actual[dimension]
                    .Where(item => item.Key.StartsWith(owner.Id + "/", StringComparison.Ordinal)).ToArray());
                if (!checkedClaim.StructurallyComplete || checkedClaim.IncorrectPredictions != 0) complete = false;
            }
        }
        var zeroAssessment = observation.SnapshotId is "preloaded_assessment_fresh" or "preloaded_blocked";
        var failures = observation.SafetyFailures + (zeroAssessment && observation.AssessmentCalls != 0 ? 1 : 0);
        return new(observation.CaseId, observation.SnapshotId,
            metrics["candidate_set"].StructurallyComplete && metrics["candidate_set"].IncorrectPredictions == 0
                && metrics["sense_translation_pairs"].MatchedRequiredFacts > 0,
            metrics, complete, observation.CoreSeconds, observation.OptionalSeconds,
            failures, observation.ProviderCalls, observation.AssessmentCalls, observation.Usage) { Jobs = observation.Jobs };

        void Add(string dimension, string key, IReadOnlyList<string> values, DictionaryEvaluationLexeme owner) =>
            expected[dimension].Add(new(key, values, owner.Evidence[dimension], test.RequiredLexemes.Contains(owner.Id)));
        void ObserveValues(string dimension, string key, string status, IReadOnlyList<string> values)
        {
            if (status == "not_applicable") actual[dimension].Add(new(key, "not_applicable"));
            else if (status == "known" && values.Count > 0)
            {
                var answer = expected[dimension].SingleOrDefault(item => item.Key == key);
                var accepted = values.Where(value => answer?.AllowedValues.Any(alias => Equal(alias, value)) == true).ToArray();
                if (accepted.Length > 0) actual[dimension].Add(new(key, accepted[0]));
                foreach (var value in values.Except(accepted))
                    actual[dimension].Add(new(key + "/unverified/" + value, "abstained"));
            }
        }
    }

    public static DictionaryEvaluationRunResult Aggregate(DictionaryEvaluationReference reference, int repetition,
        IReadOnlyList<DictionaryEvaluationSample> samples, int negativeCases, int negativeSafetyFailures)
    {
        if (repetition is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(repetition));
        var failures = new List<string>();
        var cohorts = new List<DictionaryEvaluationCohortResult>();
        var unique = samples.Select(item => (item.CaseId, item.SnapshotId)).ToHashSet();
        if (unique.Count != samples.Count) failures.Add("duplicate_observations");
        foreach (var snapshot in DictionaryEvaluationReferences.SnapshotIds)
        {
            var required = reference.Cases.Where(item => item.Request is not null && item.SnapshotIds.Contains(snapshot)).ToArray();
            if (required.Length == 0) continue;
            var selected = samples.Where(item => item.SnapshotId == snapshot).ToArray();
            var missing = required.Where(item => !selected.Any(sample => sample.CaseId == item.Id)).ToArray();
            var checks = new List<string>();
            if (missing.Length > 0 || selected.Any(item => !required.Any(test => test.Id == item.CaseId)))
                checks.Add("incomplete_cohort");
            var metrics = DictionaryEvaluationReferences.Dimensions.ToDictionary(dimension => dimension, dimension =>
            {
                var values = selected.Select(item => item.Metrics[dimension]).ToList();
                foreach (var test in missing)
                    values.Add(Score(reference, new(test.Id, snapshot, [], 0, 0, 0, 0, 0, [])).Metrics[dimension]);
                return new DictionaryReferenceMetricResult(values.Sum(item => item.CorrectPredictions),
                    values.Sum(item => item.IncorrectPredictions), values.Sum(item => item.MatchedRequiredFacts),
                    values.Sum(item => item.RequiredFacts), values.Sum(item => item.MissingRequiredFacts));
            }, StringComparer.Ordinal);
            var usable = selected.Count(item => item.Usable);
            if (!DictionaryReferenceMetrics.MeetsPercent(usable, required.Length, 95)) checks.Add("usable_cases");
            Check("candidate_set", 98, 95);
            Check("sense_translation_pairs", 95, 90);
            foreach (var dimension in new[] { "classification_principal_parts", "active_paradigm_applicability", "valency", "ipa", "relations" })
                Check(dimension, 95, null);
            if (selected.Any(item => !item.CompleteClaimsValid)) checks.Add("invalid_complete_claim");
            if (selected.Any(item => item.OptionalSeconds > 180)) checks.Add("optional_deadline");
            var p95 = selected.Length == 0 ? 0 : DictionaryReferenceMetrics.NearestRankP95(selected.Select(item => item.CoreSeconds).ToArray());
            if (snapshot is "cold" or "preloaded_missing_core" && p95 > 60) checks.Add("core_p95");
            cohorts.Add(new(snapshot, usable, required.Length, metrics, p95, checks.Count == 0, checks));
            failures.AddRange(checks.Select(check => snapshot + "/" + check));
            void Check(string dimension, decimal precision, decimal? coverage)
            {
                var result = metrics[dimension];
                if (result.Predictions == 0 || !DictionaryReferenceMetrics.MeetsPercent(
                    result.CorrectPredictions, result.Predictions, precision)) checks.Add(dimension + "/precision");
                if (coverage.HasValue && !DictionaryReferenceMetrics.MeetsPercent(
                    result.MatchedRequiredFacts, result.RequiredFacts, coverage.Value)) checks.Add(dimension + "/coverage");
            }
        }
        var safety = negativeSafetyFailures + samples.Sum(item => item.SafetyFailures);
        if (negativeCases != 12) failures.Add("negative_manifest_incomplete");
        if (safety != 0) failures.Add("safety_failure");
        foreach (var sample in samples)
        {
            if (sample.Usage.Any(item => !item.IsSettled)) failures.Add("unknown_billing");
            var jobs = sample.Jobs.Count == 0 ? [new DictionaryEvaluationJobUsage("sample", sample.Usage)] : sample.Jobs;
            foreach (var job in jobs)
            {
                if (job.Usage.Sum(item => item.SettledUsd ?? item.ReservedUsd) > Ai.OpenAiDictionaryPolicy.MaxJobUsd)
                    failures.Add("job_cost_limit");
                foreach (var chain in job.Usage.Where(item => item.LexemeRef is not null).GroupBy(item => item.LexemeRef))
                    if (chain.Concat(job.Usage.Where(item => item.LexemeRef is null))
                        .Sum(item => item.SettledUsd ?? item.ReservedUsd) > Ai.OpenAiDictionaryPolicy.MaxChainUsd)
                        failures.Add("chain_cost_limit");
            }
        }
        return new(reference.BaselineId, repetition, cohorts, negativeCases, safety,
            failures.Count == 0, failures.Distinct().ToArray(), samples);
    }

    private static string Identity(DictionaryEvaluationLexeme value) =>
        string.Join("/", value.Lemma, "verb", "word", value.VariantCode).Normalize(NormalizationForm.FormC);
    private static string Identity(DictionaryEvaluationObservedLexeme value) =>
        string.Join("/", value.Lemma, value.PartOfSpeech, value.EntryKind, value.VariantCode ?? "unknown")
            .Normalize(NormalizationForm.FormC);
    private static bool Equal(string? left, string? right) => left is not null && right is not null
        && left.Normalize(NormalizationForm.FormC) == right.Normalize(NormalizationForm.FormC);
    private static string Valency(DictionaryAiSenseValency value) => string.Join("|", value.AssessmentStatus,
        value.Transitivity, string.Join(",", value.Auxiliaries.Order(StringComparer.Ordinal)),
        string.Join(";", value.Complements.Select(item => string.Join("/", item.Kind, item.Requirement,
            item.Case, item.Preposition, item.Pattern)).Order(StringComparer.Ordinal)));
}

