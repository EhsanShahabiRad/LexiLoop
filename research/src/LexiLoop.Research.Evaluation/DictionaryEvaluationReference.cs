using Ai = LexiLoop.Infrastructure.Dictionary.Ai;
using System.Text.Json;
using System.Text.Json.Serialization;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Research.Evaluation;

public sealed record DictionaryEvaluationEvidence(string Id, string Url, DateOnly AccessedDate,
    string Section, string Scope, IReadOnlyList<string> Owners, IReadOnlyList<string> Dimensions);

public sealed record DictionaryEvaluationSense(string Id, string Definition,
    IReadOnlyList<string> DefinitionAliases, IReadOnlyList<string> EnglishAliases,
    DictionaryAiSenseValency Valency, IReadOnlyList<string> Synonyms, IReadOnlyList<string> Antonyms,
    string RelationAssessmentNote);

public sealed record DictionaryEvaluationLexeme(string Id, string Lemma, string VariantCode,
    IReadOnlyList<DictionaryEvaluationSense> Senses, DictionaryAiGrammarProfile Grammar,
    IReadOnlyList<DictionaryAiAtomicForm> AtomicForms, IReadOnlyList<string> Ipa,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Evidence);

public sealed record DictionaryEvaluationCase(string Id, DictionaryResolutionRequest? Request,
    string? NegativeJson, IReadOnlyList<string> RequiredLexemes, IReadOnlyList<string> AllowedLexemes,
    IReadOnlyList<string> SnapshotIds, IReadOnlyList<string> EvidenceClaimIds);

public sealed record DictionaryEvaluationReference(string ArtifactVersion, string BaselineId,
    string Status, DateTime FrozenAtUtc, bool HumanVerified, bool ProviderOutputUsedAsReference,
    string ScorerVersion, IReadOnlyList<DictionaryEvaluationEvidence> Evidence,
    IReadOnlyList<DictionaryEvaluationLexeme> Lexemes, IReadOnlyList<DictionaryEvaluationCase> Cases,
    IReadOnlyList<DictionaryEvaluationSnapshotProof>? SnapshotProofs = null);

public sealed record DictionaryEvaluationSnapshotProof(string CaseId, string SnapshotId,
    DateTime VerifiedAtUtc, int Tables, bool LogicalContentReproduced, bool CanonicalLookupVerified);

public sealed record DictionaryEvaluationAudit(bool Ready, IReadOnlyList<string> Gaps,
    DictionaryEvaluationReference? Reference);

public static class DictionaryEvaluationReferences
{
    public const string ArtifactVersion = "lexiloop-de-verb-reference-v1";
    public const string ScorerVersion = "lexiloop-de-verb-scorer-v1";
    public static readonly IReadOnlyList<string> Dimensions = Array.AsReadOnly(new[]
    {
        "candidate_set", "sense_translation_pairs", "classification_principal_parts",
        "active_paradigm_applicability", "valency", "ipa", "relations"
    });
    public static readonly IReadOnlyList<string> SnapshotIds = Array.AsReadOnly(new[]
    {
        "cold", "preloaded_usable", "preloaded_missing_core", "preloaded_missing_common_sense",
        "preloaded_assessment_due", "preloaded_assessment_fresh", "preloaded_blocked",
        "preloaded_mixed_homograph"
    });
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
        MaxDepth = 32
    };

    public static DictionaryEvaluationAudit Read(string json, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 8_388_608)
            return new(false, ["reference/missing_or_oversized"], null);
        try
        {
            using var document = JsonDocument.Parse(json, new() { MaxDepth = 32 });
            UniqueProperties(document.RootElement);
            var root = document.RootElement;
            if (!root.TryGetProperty("artifactVersion", out var version)
                || version.GetString() != ArtifactVersion)
                return PreparationAudit(root);
            var reference = JsonSerializer.Deserialize<DictionaryEvaluationReference>(json, Json)
                ?? throw new JsonException();
            var gaps = Validate(reference, utcNow);
            return new(gaps.Count == 0, gaps, gaps.Count == 0 ? reference : null);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException
            or InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            return new(false, ["reference/invalid_contract"], null);
        }
    }

    public static DictionaryEvaluationReference ReadForSnapshotPreparation(string json, DateTime utcNow)
    {
        using var document = JsonDocument.Parse(json, new() { MaxDepth = 32 });
        UniqueProperties(document.RootElement);
        var reference = JsonSerializer.Deserialize<DictionaryEvaluationReference>(json, Json)
            ?? throw new JsonException();
        if (Validate(reference, utcNow, false, false).Count != 0)
            throw new InvalidOperationException("Required checked linguistic facts are incomplete; snapshots cannot be prepared.");
        return reference;
    }

    public static IReadOnlyList<string> Validate(DictionaryEvaluationReference reference, DateTime utcNow,
        bool requireFreeze = true, bool requireSnapshots = true)
    {
        var gaps = new List<string>();
        if (reference.ArtifactVersion != ArtifactVersion || string.IsNullOrWhiteSpace(reference.BaselineId)
            || reference.HumanVerified || reference.ProviderOutputUsedAsReference || reference.ScorerVersion != ScorerVersion)
            gaps.Add("reference/freeze_or_provenance");
        if (requireFreeze && (reference.Status != "frozen_reference_baseline"
            || reference.FrozenAtUtc.Kind != DateTimeKind.Utc || reference.FrozenAtUtc > utcNow
            || reference.FrozenAtUtc.Year < 2026)) gaps.Add("reference/not_frozen");
        var evidence = reference.Evidence.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var owners = reference.Lexemes.ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (owners.Count == 0) gaps.Add("reference/no_lexemes");
        foreach (var item in evidence.Values)
            if (!Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || !string.IsNullOrEmpty(uri.UserInfo) || item.AccessedDate > DateOnly.FromDateTime(utcNow)
                || item.AccessedDate.Year < 2026 || string.IsNullOrWhiteSpace(item.Section)
                || string.IsNullOrWhiteSpace(item.Scope) || item.Owners.Count == 0 || item.Dimensions.Count == 0)
                gaps.Add("evidence/" + item.Id);
        bool Proven(string owner, string dimension, IReadOnlyList<string> claims) =>
            claims.Count > 0 && claims.All(id => evidence.TryGetValue(id, out var claim)
                && claim.Owners.Contains(owner) && claim.Dimensions.Contains(dimension)
                && !gaps.Contains("evidence/" + id));
        foreach (var owner in owners.Values)
        {
            try
            {
                new DictionaryAiLexicalIdentity("de-verb-lexical-identity-v1", owner.VariantCode).Validate();
                if (string.IsNullOrWhiteSpace(owner.Lemma) || owner.Lemma.Length > 256
                    || owner.Lemma == "möchten" || owner.Senses.Count is 0 or > 64 || owner.Ipa.Count == 0
                    || owner.Ipa.Any(string.IsNullOrWhiteSpace))
                    gaps.Add("lexeme/" + owner.Id + "/identity_or_core");
                foreach (var dimension in Dimensions)
                    if (!owner.Evidence.TryGetValue(dimension, out var claims) || !Proven(owner.Id, dimension, claims))
                        gaps.Add("lexeme/" + owner.Id + "/" + dimension + "/evidence");
                var senseIds = owner.Senses.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
                if (senseIds.Count != owner.Senses.Count) gaps.Add("lexeme/" + owner.Id + "/duplicate_sense");
                foreach (var sense in owner.Senses)
                    if (string.IsNullOrWhiteSpace(sense.Definition) || sense.EnglishAliases.Count == 0
                        || sense.EnglishAliases.Any(string.IsNullOrWhiteSpace)
                        || sense.Valency.SenseRef != sense.Id || sense.Valency.AssessmentStatus != "known"
                        || string.IsNullOrWhiteSpace(sense.RelationAssessmentNote))
                        gaps.Add("sense/" + owner.Id + "/" + sense.Id);
                var context = new DictionaryAiComponentContext("owner", owner.Lemma, "verb", "word",
                    owner.Senses.Select(item => new DictionaryAiComponentSense(item.Id, item.Definition,
                        "de", null, null, null)).ToArray());
                var grammar = new DictionaryAiGrammarProfile(owner.Grammar.Classification,
                    owner.Grammar.PrincipalParts, owner.Grammar.ActiveParadigms,
                    owner.Senses.Select(item => item.Valency).ToArray());
                new DictionaryAiGrammarContract(Ai.OpenAiDictionaryPolicy.ComponentLimits(), ["de", "en"], ["verb"])
                    .ValidateRequest(new(owner.Lemma, "de", "de", "en", "de-verb-v1",
                        new(context, owner.AtomicForms.Select((form, index) =>
                            new DictionaryAiExistingForm("form_" + index, form)).ToArray(),
                            [new("profile", "verb", grammar)])));
                if (!new[] { "conjugation_class", "separability", "reflexivity", "auxiliary_selection", "verb_kind" }
                    .All(key => grammar.Classification.Any(item => item.Key == key && item.AssessmentStatus == "known"))
                    || !new[] { "infinitive", "present_3sg", "preterite", "past_participle", "auxiliary" }
                    .All(key => grammar.PrincipalParts.Any(item => item.Key == key && item.AssessmentStatus == "known")))
                    gaps.Add("lexeme/" + owner.Id + "/principal_parts");
                foreach (var slot in RequiredSlots())
                    if (!grammar.ActiveParadigms.Any(item => Slot(item) == slot
                        && (item.AssessmentStatus == "known" && item.Forms.Count > 0
                            || item.AssessmentStatus == "not_applicable" && !string.IsNullOrWhiteSpace(item.Note))))
                        gaps.Add("lexeme/" + owner.Id + "/slot/" + slot);
                if (grammar.ActiveParadigms.Any(item => item.AssessmentStatus == "unknown"))
                    gaps.Add("lexeme/" + owner.Id + "/unknown_slot");
            }
            catch (DictionaryAiContractException) { gaps.Add("lexeme/" + owner.Id + "/invalid_grammar"); }
        }
        var manifest = Manifest();
        if (reference.Cases.Count != 60 || reference.Cases.Select(item => item.Id).Distinct().Count() != 60
            || !reference.Cases.Select(item => item.Id).Order().SequenceEqual(manifest.Keys.Order()))
            gaps.Add("manifest/complete_60_case_inventory");
        foreach (var item in reference.Cases)
        {
            if (!manifest.TryGetValue(item.Id, out var request) || request != item.Request)
                gaps.Add("case/" + item.Id + "/directed_request");
            if (item.Request is null)
            {
                if (string.IsNullOrWhiteSpace(item.NegativeJson)) gaps.Add("case/" + item.Id + "/negative");
                continue;
            }
            if (item.RequiredLexemes.Count == 0 || item.RequiredLexemes.Any(id => !owners.ContainsKey(id))
                || item.AllowedLexemes.Any(id => !owners.ContainsKey(id))
                || item.RequiredLexemes.Except(item.AllowedLexemes).Any()
                || !Proven(item.Id, "candidate_set", item.EvidenceClaimIds))
                gaps.Add("case/" + item.Id + "/candidate_set");
            var requiredOwners = item.RequiredLexemes.Where(owners.ContainsKey).Select(id => owners[id]).ToArray();
            var queryText = item.Request.Text.StartsWith("sich ", StringComparison.Ordinal)
                ? item.Request.Text[5..] : item.Request.Text;
            if (item.Request.QueryLanguage == "de" && !requiredOwners.Any(owner => owner.Lemma == queryText
                || owner.AtomicForms.Any(form => form.FormText == queryText)))
                gaps.Add("case/" + item.Id + "/direct_identity");
            if (item.Id is "D23" or "D24" or "G01" or "G02" or "G03")
                foreach (var variant in new[] { "separable_prefix_stress", "inseparable_stem_stress" })
                    if (!requiredOwners.Any(owner => owner.Lemma == queryText && owner.VariantCode == variant))
                        gaps.Add("case/" + item.Id + "/required_ambiguity/" + variant);
            if (item.Id == "G12" && (requiredOwners.Length != 1 || requiredOwners[0].Lemma != "mögen"))
                gaps.Add("case/G12/moegen_owner");
            var englishQuery = item.Request.Text switch
            {
                "going" or "went" => "go", "helped" => "help", "gave" => "give", "taken" => "take", _ => item.Request.Text
            };
            if (item.Request.QueryLanguage == "en" && requiredOwners.Any(owner => !owner.Senses
                .Any(sense => sense.EnglishAliases.Contains(englishQuery))))
                gaps.Add("case/" + item.Id + "/reverse_binding");
            if (new[] { "cold", "preloaded_usable" }.Except(item.SnapshotIds).Any()
                || item.SnapshotIds.Except(SnapshotIds).Any())
                gaps.Add("case/" + item.Id + "/snapshots");
            if (requireSnapshots)
                foreach (var snapshot in item.SnapshotIds)
                {
                    var proofs = (reference.SnapshotProofs ?? []).Where(proof => proof.CaseId == item.Id
                        && proof.SnapshotId == snapshot).ToArray();
                    if (proofs.Length != 1 || proofs[0].Tables != 22 || !proofs[0].LogicalContentReproduced
                        || !proofs[0].CanonicalLookupVerified || proofs[0].VerifiedAtUtc.Kind != DateTimeKind.Utc
                        || proofs[0].VerifiedAtUtc > reference.FrozenAtUtc)
                        gaps.Add("snapshot/" + item.Id + "/" + snapshot + "/not_verified_before_freeze");
                }
        }
        if (SnapshotIds.Except(reference.Cases.SelectMany(item => item.SnapshotIds)).Any())
            gaps.Add("snapshots/complete_state_inventory");
        return gaps;
    }

    public static IReadOnlyDictionary<string, DictionaryResolutionRequest?> Manifest()
    {
        var result = new Dictionary<string, DictionaryResolutionRequest?>(StringComparer.Ordinal);
        Add("D", ["gehen", "ging", "gegangen", "machen", "gemacht", "sein", "haben", "werden",
            "helfen", "geben", "nehmen", "wissen", "können", "müssen", "wollen", "mögen", "warten",
            "denken", "sich erinnern", "anrufen", "aufstehen", "regnen", "übersetzen", "umfahren"], "de");
        Add("R", ["go", "going", "went", "walk", "help", "helped", "give", "gave", "take", "taken",
            "remember", "call"], "en");
        Add("G", ["überführen", "unterstellen", "durchschauen", "zurückkommen", "teilnehmen",
            "anfangen", "sich freuen", "sich beeilen", "gelingen", "fehlen", "dürfen", "möchten"], "de");
        for (var index = 1; index <= 12; index++) result.Add("N" + index.ToString("D2"), null);
        return result;
        void Add(string prefix, string[] values, string language)
        {
            for (var index = 0; index < values.Length; index++)
                result.Add(prefix + (index + 1).ToString("D2"), new(values[index], language, "de", "en"));
        }
    }

    public static IEnumerable<string> RequiredSlots()
    {
        var tenses = new Dictionary<string, string[]>
        {
            ["indicative"] = ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"],
            ["subjunctive_i"] = ["present", "perfect", "future_i", "future_ii"],
            ["subjunctive_ii"] = ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"]
        };
        foreach (var group in tenses)
            foreach (var tense in group.Value)
                foreach (var number in new[] { "singular", "plural" })
                    foreach (var person in new[] { "first", "second", "third" })
                        yield return string.Join("/", group.Key, tense, person, number);
        yield return "imperative/present/second/singular";
        yield return "imperative/present/second/plural";
        yield return "imperative/present/formal/";
    }

    public static string Slot(DictionaryAiActiveParadigmSlot slot) =>
        string.Join("/", slot.Mood, slot.Tense, slot.Person, slot.Number);

    private static DictionaryEvaluationAudit PreparationAudit(JsonElement root)
    {
        var gaps = new List<string> { "reference/not_a_complete_frozen_reference" };
        if (root.TryGetProperty("lexemes", out var lexemes))
            foreach (var owner in lexemes.EnumerateArray())
                if (owner.TryGetProperty("dimensionExpectations", out var dimensions))
                    foreach (var dimension in dimensions.EnumerateObject())
                        if (dimension.Value.GetProperty("value").ValueKind == JsonValueKind.Null)
                            gaps.Add("lexeme/" + owner.GetProperty("id").GetString() + "/" + dimension.Name);
        if (root.TryGetProperty("cases", out var cases))
            foreach (var item in cases.EnumerateArray())
                if (item.TryGetProperty("request", out var request) && request.ValueKind != JsonValueKind.Null
                    && item.TryGetProperty("candidateExpectation", out var expectation)
                    && expectation.GetProperty("status").GetString() != "reference_checked")
                    gaps.Add("case/" + item.GetProperty("id").GetString() + "/candidate_set");
        if (root.TryGetProperty("snapshots", out var snapshots))
            foreach (var item in snapshots.EnumerateArray())
                if (item.GetProperty("status").GetString() != "built_and_verified")
                    gaps.Add("snapshot/" + item.GetProperty("id").GetString());
        return new(false, gaps, null);
    }

    private static void UniqueProperties(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in node.EnumerateObject())
            {
                if (!names.Add(item.Name)) throw new JsonException();
                UniqueProperties(item.Value);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
            foreach (var item in node.EnumerateArray()) UniqueProperties(item);
    }
}

