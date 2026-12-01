using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

internal static class SyntheticEvaluationReference
{
    internal static DictionaryEvaluationReference Create()
    {
        var now = DateTime.UtcNow.AddMinutes(-1);
        var manifest = DictionaryEvaluationReferences.Manifest();
        var owners = new Dictionary<string, DictionaryEvaluationLexeme>(StringComparer.Ordinal);
        var cases = new List<DictionaryEvaluationCase>();
        foreach (var item in manifest)
        {
            if (item.Value is null)
            {
                cases.Add(new(item.Key, null, EvaluationCommand.NegativeJson(item.Key), [], [], [], []));
                continue;
            }
            var text = item.Value.Text;
            var lemma = text switch
            {
                "ging" or "gegangen" or "go" or "going" or "went" or "walk" => "gehen",
                "gemacht" => "machen", "help" or "helped" => "helfen",
                "give" or "gave" => "geben", "take" or "taken" => "nehmen",
                "remember" or "sich erinnern" => "erinnern", "call" => "anrufen",
                "sich freuen" => "freuen", "sich beeilen" => "beeilen", "möchten" => "mögen", _ => text
            };
            var variants = lemma is "übersetzen" or "umfahren" or "überführen" or "unterstellen" or "durchschauen"
                ? new[] { "separable_prefix_stress", "inseparable_stem_stress" } : ["simple"];
            var ids = new List<string>();
            foreach (var variant in variants)
            {
                var id = lemma + "_" + variant;
                ids.Add(id);
                if (!owners.ContainsKey(id)) owners.Add(id, Owner(id, lemma, variant));
            }
            var snapshots = new List<string> { "cold", "preloaded_usable" };
            if (item.Key == "D01") snapshots.AddRange(DictionaryEvaluationReferences.SnapshotIds
                .Where(id => id is not ("cold" or "preloaded_usable" or "preloaded_mixed_homograph")));
            if (item.Key == "D23") snapshots.Add("preloaded_mixed_homograph");
            cases.Add(new(item.Key, item.Value, null, ids, ids, snapshots, ["synthetic_source"]));
        }
        var proof = cases.SelectMany(item => item.SnapshotIds.Select(snapshot =>
            new DictionaryEvaluationSnapshotProof(item.Id, snapshot, now.AddMinutes(-1), 22, true, true))).ToArray();
        var evidence = new DictionaryEvaluationEvidence("synthetic_source",
            "https://www.duden.de/rechtschreibung/gehen", DateOnly.FromDateTime(now),
            "Synthetic test scaffolding, not checked lexical evidence",
            "Structural unit-test fixture only; never a live linguistic baseline.",
            owners.Keys.Concat(cases.Select(item => item.Id)).ToArray(), DictionaryEvaluationReferences.Dimensions);
        return new(DictionaryEvaluationReferences.ArtifactVersion, "synthetic-unit-test-not-linguistic",
            "frozen_reference_baseline", now, false, false, DictionaryEvaluationReferences.ScorerVersion,
            [evidence], owners.Values.ToArray(), cases, proof);
    }

    internal static DictionaryEvaluationObservedLexeme Observed(DictionaryEvaluationLexeme owner) =>
        new(owner.Lemma, "verb", "word", owner.VariantCode,
            owner.Senses.Select(sense => new DictionaryEvaluationObservedSense(sense.Id, sense.Definition,
                [sense.EnglishAliases[0]], sense.Valency, sense.Synonyms, sense.Antonyms, true, true)).ToArray(),
            owner.Grammar, owner.AtomicForms, owner.Ipa, []);

    internal static DictionaryEvaluationSample Score(DictionaryEvaluationReference reference, DictionaryEvaluationCase test,
        string snapshot, IReadOnlyList<DictionaryEvaluationObservedLexeme>? observed = null) =>
        DictionaryEvaluationScorer.Score(reference, new(test.Id, snapshot,
            observed ?? test.RequiredLexemes.Select(id => Observed(reference.Lexemes.Single(owner => owner.Id == id))).ToArray(),
            1, 1, 0, 0, 0, []));

    private static DictionaryEvaluationLexeme Owner(string id, string lemma, string variant)
    {
        var english = lemma switch
        {
            "gehen" => new[] { "go", "walk" }, "helfen" => ["help"], "geben" => ["give"],
            "nehmen" => ["take"], "erinnern" => ["remember"], "anrufen" => ["call"], _ => [id + "_english"]
        };
        var senses = new[]
        {
            new DictionaryEvaluationSense("sense_first", "synthetic first " + id, [], english,
                new("sense_first", "known", "intransitive", ["haben"], [], null), [], [], "Synthetic assessed empty."),
            new DictionaryEvaluationSense("sense_second", "synthetic second " + id, [], [id + "_second"],
                new("sense_second", "known", "intransitive", ["haben"], [], null), [], [], "Synthetic assessed empty.")
        };
        var features = new[]
        {
            new DictionaryAiGrammarFeature("conjugation_class", "known", ["weak"], null),
            new DictionaryAiGrammarFeature("separability", "known", [variant == "separable_prefix_stress" ? "separable" : "non_separable"], null),
            new DictionaryAiGrammarFeature("reflexivity", "known", ["non_reflexive"], null),
            new DictionaryAiGrammarFeature("auxiliary_selection", "known", ["haben"], null),
            new DictionaryAiGrammarFeature("verb_kind", "known", ["lexical"], null)
        };
        var parts = new[] { "infinitive", "present_3sg", "preterite", "past_participle", "auxiliary" }
            .Select(key => new DictionaryAiGrammarFeature(key, "known", [key == "auxiliary" ? "haben" : lemma], null)).ToArray();
        var slots = DictionaryEvaluationReferences.RequiredSlots().Select(key =>
        {
            var pieces = key.Split('/');
            return new DictionaryAiActiveParadigmSlot(pieces[0], pieces[1], pieces[2],
                pieces[3].Length == 0 ? null : pieces[3], "known", ["synthetic_form"], null);
        }).ToArray();
        var aliases = lemma switch
        {
            "gehen" => new[] { "ging", "gegangen" }, "machen" => ["gemacht"], "mögen" => ["möchten"], _ => Array.Empty<string>()
        };
        return new(id, lemma, variant, senses, new(features, parts, slots, senses.Select(item => item.Valency).ToArray()),
            aliases.Select(text => new DictionaryAiAtomicForm(text, "inflected", null, null, null, null)).ToArray(),
            ["[a]"], DictionaryEvaluationReferences.Dimensions.ToDictionary(dimension => dimension,
                _ => (IReadOnlyList<string>)new[] { "synthetic_source" }));
    }
}

