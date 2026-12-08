using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    public async Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken)
    {
        await using var db = Open();
        return await DiscoverCoreAsync(db, request, cancellationToken);
    }

    private static async Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverCoreAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        var (learning, reference) = await LanguagesAsync(db, token);
        var text = Word.NormalizeSearch(request.Text);
        var query = db.WordLexemes.AsNoTracking().Include(item => item.Word)
            .Where(item => item.Word.LanguageId == learning);
        if (request.QueryLanguage == "de")
        {
            query = query.Where(item => item.Word.SearchText == text || item.Forms.Any(form => form.SearchText == text));
        }
        else
        {
            query = query.Where(item => item.Senses.Any(sense => sense.Translations.Any(translation =>
                translation.TargetLanguageId == reference && (translation.SearchTranslationText == text
                    || db.WordForms.Any(form => form.SearchText == text && form.WordLexeme.Word.LanguageId == reference
                        && (form.WordLexemeId == translation.TargetWordLexemeId
                            || !translation.TargetWordLexemeId.HasValue && form.WordLexeme.WordId == translation.TargetWordId))
                    || db.Words.Any(word => word.Id == translation.TargetWordId && word.SearchText == text)))));
        }

        var lexemes = await query.OrderBy(item => item.Id).ToArrayAsync(token);
        var parts = await db.PartsOfSpeech.AsNoTracking().ToDictionaryAsync(part => part.Id, part => part.Code, token);
        return lexemes.Where(item => item.PartOfSpeechId.HasValue && parts.ContainsKey(item.PartOfSpeechId.Value))
            .Select(item => new DictionaryAiQueryResolutionCandidate(item.Word.Text, parts[item.PartOfSpeechId!.Value],
                Kind(item.EntryKind), request.QueryLanguage == "en" ? "reference_translation"
                    : item.Word.SearchText == text ? "headword" : "inflected_form", request.Text))
            .Distinct().ToArray();
    }

    private static async Task<(Guid Learning, Guid Reference)> LanguagesAsync(LexiLoopDbContext db, CancellationToken token)
    {
        var rows = await db.Languages.AsNoTracking().Where(item => item.IsActive && (item.Code == "de" || item.Code == "en"))
            .ToDictionaryAsync(item => item.Code, item => item.Id, token);
        if (!rows.TryGetValue("de", out var learning) || !rows.TryGetValue("en", out var reference))
        {
            throw new DictionaryAiProviderException("unsupported_profile");
        }

        return (learning, reference);
    }

    private static Task<WordLexeme?> GraphAsync(LexiLoopDbContext db, Guid id, CancellationToken token) =>
        db.WordLexemes.Include(item => item.Word).Include(item => item.Senses).ThenInclude(sense => sense.Translations)
            .Include(item => item.Senses).ThenInclude(sense => sense.Definitions)
            .Include(item => item.Forms).Include(item => item.GrammarProfiles).Include(item => item.Pronunciations)
            .Include(item => item.LexicalRelations).Include(item => item.ComponentStates).AsSplitQuery()
            .SingleOrDefaultAsync(item => item.Id == id, token);

    private static async Task<WordLexeme?> FindLexemeAsync(LexiLoopDbContext db,
        DictionaryAiQueryResolutionCandidate candidate, Guid language, CancellationToken token)
    {
        var text = Word.Normalize(candidate.Lemma);
        var part = await db.PartsOfSpeech.SingleAsync(item => item.Code == candidate.PartOfSpeechCode, token);
        var kind = Enum.Parse<LexicalEntryKind>(candidate.EntryKind, true);
        var ids = await db.WordLexemes.Where(item => item.Word.LanguageId == language && item.Word.NormalizedText == text
            && item.PartOfSpeechId == part.Id && item.EntryKind == kind).Select(item => item.Id).ToArrayAsync(token);
        if (ids.Length > 1)
        {
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        }

        return ids.Length == 0 ? null : await GraphAsync(db, ids[0], token);
    }

    private static async Task<DictionaryComponentState[]> EnsureStatesAsync(
        LexiLoopDbContext db, WordLexeme lexeme, string stage, Guid reference, CancellationToken token)
    {
        var type = stage switch
        {
            "sense_inventory" => DictionaryComponentType.SenseInventory,
            "translation_completion" => DictionaryComponentType.Translations,
            "grammar_morphology" => DictionaryComponentType.GrammarMorphology,
            "lexical_relations" => DictionaryComponentType.LexicalRelations,
            "pronunciation" => DictionaryComponentType.Pronunciations,
            _ => throw new DictionaryAiProviderException("unsupported_stage")
        };
        if (type == DictionaryComponentType.Translations && lexeme.Senses.Count == 0)
        {
            throw new DictionaryAiProviderException("core_required");
        }

        var result = new List<DictionaryComponentState>();
        foreach (var sense in type == DictionaryComponentType.Translations
            ? lexeme.Senses.OrderBy(item => item.Id).Cast<WordSense?>() : new WordSense?[] { null })
        {
            var state = lexeme.ComponentStates.SingleOrDefault(item => item.ComponentType == type
                && item.WordSenseId == sense?.Id && item.ReferenceLanguageId == (sense is null ? null : reference));
            if (state is null)
            {
                state = lexeme.AddComponentState(type, DictionaryComponentCoverageStatus.Missing,
                    DictionaryComponentReviewStatus.Unreviewed, "de-verb-v1", sense, sense is null ? null : reference);
                db.DictionaryComponentStates.Add(state);
            }

            result.Add(state);
        }

        await db.SaveChangesAsync(token);
        return result.ToArray();
    }

    private object BuildRequest(DictionaryResolutionRequest request, WordLexeme lexeme, string stage, Guid reference)
    {
        var pronunciationOnly = stage == "pronunciation";
        if (!pronunciationOnly && lexeme.Senses.Any(sense => !string.IsNullOrWhiteSpace(sense.DefinitionText)
            && sense.DefinitionLanguageId.HasValue
            && sense.DefinitionLanguageId != lexeme.Word.LanguageId && sense.DefinitionLanguageId != reference))
        {
            throw new DictionaryAiProviderException("unsupported_language_context");
        }

        var senses = lexeme.Senses.OrderBy(item => item.Id).ToArray();
        DictionaryAiComponentSense SenseEvidence(WordSense sense)
        {
            var definition = sense.DefinitionText;
            var language = sense.DefinitionLanguageId.HasValue
                ? sense.DefinitionLanguageId == lexeme.Word.LanguageId ? "de" : "en" : null;
            if (string.IsNullOrWhiteSpace(definition))
            {
                var glosses = sense.Translations.Where(item => item.TargetLanguageId == reference
                    && !string.IsNullOrWhiteSpace(item.TranslationText)).OrderBy(item => item.Id)
                    .Select(item => item.TranslationText).ToArray();
                definition = glosses.Length == 0 ? null : string.Join("; ", glosses);
                language = definition is null ? null : "en";
            }

            var labels = DictionarySenseMetadata.Read(sense);
            return new(Ref(sense.Id, "sense"), definition, language, sense.UsageNote, labels.RegisterLabel, labels.DomainLabel);
        }

        var component = new DictionaryAiComponentContext(Ref(lexeme.Id, "lexeme"), lexeme.Word.Text, "verb",
            Kind(lexeme.EntryKind), senses.Select(sense => pronunciationOnly
                // Keep the owner-bound references required by the current request contract, without meanings.
                ? new DictionaryAiComponentSense(Ref(sense.Id, "sense"), null, null, null, null, null)
                : SenseEvidence(sense)).ToArray());

        DictionaryAiEnrichmentContext CoreContext() => new(component.LexemeRef, component.Lemma,
            component.PartOfSpeechCode, component.EntryKind, component.Senses.Select((sense, index) =>
                new DictionaryAiSenseContext(sense.Reference, sense.DefinitionText, sense.DefinitionLanguage,
                    sense.UsageNote, sense.RegisterLabel, sense.DomainLabel,
                    senses[index].Translations.Where(item => item.TargetLanguageId == reference).OrderBy(item => item.Id)
                        .Select(item => new DictionaryAiTranslationContext(Ref(item.Id, "translation"), item.TranslationText,
                            "en", item.UsageNote, item.RegisterLabel)).ToArray())).ToArray());
        return stage switch
        {
            "sense_inventory" => new DictionaryAiSenseInventoryRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", CoreContext()),
            "translation_completion" => new DictionaryAiTranslationCompletionRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", CoreContext()),
            "grammar_morphology" => new DictionaryAiGrammarRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                new(component, lexeme.Forms.OrderBy(item => item.Id).Select(item => new DictionaryAiExistingForm(Ref(item.Id, "form"),
                    new(item.FormText, item.FormType, item.Mood, item.Tense, item.GrammaticalPerson, item.GrammaticalNumber))).ToArray(),
                    lexeme.GrammarProfiles.OrderBy(item => item.Id).Select(item =>
                        new DictionaryAiExistingGrammarProfile(Ref(item.Id, "profile"), item.ProfileType, ReadGrammar(item))).ToArray())),
            "lexical_relations" => new DictionaryAiLexicalRelationsRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                new(component, lexeme.LexicalRelations.Where(item => item.SourceSenseId.HasValue && item.TargetLanguageId == lexeme.Word.LanguageId
                    && item.RelationType is "synonym" or "antonym").OrderBy(item => item.Id).Select(item =>
                    {
                        var metadata = RelationMetadata(item);
                        return new DictionaryAiExistingRelation(Ref(item.Id, "relation"), Ref(item.SourceSenseId!.Value, "sense"),
                            item.RelationType, new(item.TargetText, "de", metadata.UsageNote, metadata.RegisterLabel));
                    }).ToArray())),
            "pronunciation" => new DictionaryAiPronunciationRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                new(component, lexeme.Forms.OrderBy(item => item.Id).Select(item =>
                        new DictionaryAiPronunciationFormContext(Ref(item.Id, "form"), item.FormText)).ToArray(),
                    lexeme.Pronunciations.Where(item => item.LanguageId == lexeme.Word.LanguageId).OrderBy(item => item.Id).Select(item =>
                        new DictionaryAiExistingPronunciation(Ref(item.Id, "pronunciation"),
                            item.WordFormId.HasValue ? Ref(item.WordFormId.Value, "form") : null, item.Text, "de",
                            item.Ipa, item.Accent, item.Region)).ToArray())),
            _ => throw new DictionaryAiProviderException("unsupported_stage")
        };
    }

    private DictionaryAiGrammarProfile ReadGrammar(WordGrammarProfile item)
    {
        var profile = new DictionaryAiGrammarProfile([], [], [], []);
        using var document = OptionalMetadata(item.FeaturesJson);
        try
        {
            if (document is not null && document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.EnumerateObject().Any(property => property.Name == "schemaVersion"
                    && property.Value.ValueKind == JsonValueKind.String
                    && property.Value.GetString() == DictionaryAiGrammarContract.SchemaVersion))
            {
                RejectAmbiguousMetadata(document.RootElement, "unsupported_grammar_context");
                var stored = document.RootElement.Deserialize<StoredGrammar>(Json);
                if (stored?.Profile is { } data)
                {
                    profile = new(data.Classification ?? [], data.PrincipalParts ?? [], data.ActiveParadigms ?? [],
                        (data.SenseValency ?? []).Select(value =>
                        {
                            if (value is null || !Guid.TryParse(value.SenseRef, out var senseId)
                                || !item.WordLexeme.Senses.Any(sense => sense.Id == senseId))
                                throw new DictionaryAiProviderException("unsupported_grammar_context");
                            return value with { SenseRef = Ref(senseId, "sense") };
                        }).ToArray());
                }
            }
            else if (document is not null && document.RootElement.ValueKind == JsonValueKind.Object)
            {
                profile = ReadLegacyGrammar(item.ProfileType, document.RootElement);
            }

            var classification = profile.Classification.ToList();
            void Include(string key, string? value)
            {
                if (value is null) return;
                var known = classification.Where(feature => feature is not null && feature.Key == key).ToArray();
                if (known.Length > 1) throw new DictionaryAiProviderException("unsupported_grammar_context");
                if (known.Length == 0)
                {
                    classification.Add(new(key, "known", [value], null));
                    return;
                }

                var existing = known[0];
                if (existing.AssessmentStatus == "unknown" && existing.Values is { Count: 0 })
                    classification[classification.IndexOf(existing)] = new(key, "known", [value], existing.Note);
                else if (existing.AssessmentStatus != "known" || existing.Values is null
                    || !existing.Values.Contains(value, StringComparer.Ordinal))
                    throw new DictionaryAiProviderException("unsupported_grammar_context");
            }

            Include("conjugation_class", item.ConjugationClass is "weak" or "strong" or "mixed" or "irregular"
                ? item.ConjugationClass : null);
            Include("separability", item.IsSeparable.HasValue ? item.IsSeparable.Value ? "separable" : "non_separable" : null);
            Include("reflexivity", item.IsReflexive.HasValue ? item.IsReflexive.Value ? "reflexive" : "non_reflexive" : null);
            var auxiliary = item.PrimaryAuxiliaryVerb is "haben" or "sein" ? item.PrimaryAuxiliaryVerb : null;
            Include("auxiliary_selection", auxiliary);
            if (auxiliary is not null && profile.PrincipalParts.Any(feature => feature is not null
                && feature.Key == "auxiliary" && feature.AssessmentStatus == "known"
                && (feature.Values is null || !feature.Values.Contains(auxiliary, StringComparer.Ordinal))))
                throw new DictionaryAiProviderException("unsupported_grammar_context");

            var conjugation = classification.FirstOrDefault(feature => feature is not null && feature.Key == "conjugation_class");
            if (item.IsIrregular.HasValue && (conjugation is not null || item.IsIrregular.Value))
            {
                // Morphological class and exceptional stem behavior are independent source facts.
                var note = $"Legacy irregularity flag: {(item.IsIrregular.Value ? "true" : "false")}.";
                if (conjugation is null) classification.Add(new("conjugation_class", "unknown", [], note));
                else classification[classification.IndexOf(conjugation)] = conjugation with
                    { Note = GrammarEvidenceNote(conjugation.Note, note) };
            }
            profile = profile with { Classification = classification };

            var owner = item.WordLexeme;
            new DictionaryAiGrammarContract(OpenAiDictionaryPolicy.ComponentLimits(), ["de", "en"], ["verb"])
                .ValidateRequest(new(owner.Word.Text, "de", "de", "en", "de-verb-v1",
                    new(new(Ref(owner.Id, "lexeme"), owner.Word.Text, "verb", Kind(owner.EntryKind),
                        owner.Senses.OrderBy(sense => sense.Id).Select(sense =>
                            new DictionaryAiComponentSense(Ref(sense.Id, "sense"), null, null, null, null, null)).ToArray()),
                        [], [new(Ref(item.Id, "profile"), item.ProfileType, profile)])));
            return profile;
        }
        catch (Exception exception) when (exception is JsonException or DictionaryAiContractException)
        {
            throw new DictionaryAiProviderException("unsupported_grammar_context");
        }
    }

    private static DictionaryAiGrammarProfile ReadLegacyGrammar(string type, JsonElement root)
    {
        if (type is not ("verb_grammar" or "verb_principal_parts" or "verb_conjugation")) return new([], [], [], []);
        RejectAmbiguousMetadata(root, "unsupported_grammar_context");
        var classification = new List<DictionaryAiGrammarFeature>();
        var principal = new List<DictionaryAiGrammarFeature>();
        var paradigms = new List<DictionaryAiActiveParadigmSlot>();
        static JsonElement Member(JsonElement value, string name) => value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty(name, out var member) ? member : default;
        static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        static string[] Texts(JsonElement value) => value.ValueKind == JsonValueKind.Array
            && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String)
                ? value.EnumerateArray().Select(item => item.GetString()!).Where(item => !string.IsNullOrWhiteSpace(item))
                    .Distinct(StringComparer.Ordinal).ToArray() : [];
        void Feature(string key, params string[] values)
        {
            if (values.Length > 0) classification.Add(new(key, "known", values, null));
        }

        if (type == "verb_grammar")
        {
            var verb = Member(root, "verb_type");
            var conjugation = Text(Member(verb, "conjugation_type"));
            if (conjugation is "weak" or "strong" or "mixed" or "irregular") Feature("conjugation_class", conjugation);
            var regularity = Text(Member(verb, "regularity"));
            if (regularity is "regular" or "irregular")
            {
                var note = $"Legacy regularity: {regularity}.";
                if (classification.Count == 0) classification.Add(new("conjugation_class", "unknown", [], note));
                else classification[0] = classification[0] with { Note = note };
            }
            var separability = Text(Member(verb, "separability"));
            if (separability is "separable" or "non_separable" or "context_dependent") Feature("separability", separability);
            else if (separability == "inseparable") Feature("separability", "non_separable");
            var auxiliaries = Texts(Member(root, "auxiliary_verbs"));
            if (auxiliaries.All(value => value is "haben" or "sein")) Feature("auxiliary_selection", auxiliaries);
            var reflexive = Member(root, "reflexive_values");
            if (reflexive.ValueKind == JsonValueKind.Array && reflexive.GetArrayLength() > 0
                && reflexive.EnumerateArray().All(value => value.ValueKind is JsonValueKind.True or JsonValueKind.False))
            {
                var values = reflexive.EnumerateArray().Select(value => value.GetBoolean()).Distinct().ToArray();
                Feature("reflexivity", values.Length == 2 ? "optional_reflexive" : values[0] ? "reflexive" : "non_reflexive");
            }
            // Aggregate legacy transitivity/impersonality does not establish the valency of any particular sense.
        }
        else if (type == "verb_principal_parts")
        {
            foreach (var (legacy, key) in new (string, string)[]
            {
                ("infinitive", "infinitive"), ("third_person_singular_present", "present_3sg"),
                ("preterite", "preterite"), ("past_participle", "past_participle"), ("auxiliaries", "auxiliary")
            })
            {
                var part = Member(root, legacy);
                var forms = Texts(Member(part, "forms"));
                if (Text(Member(part, "status")) == "available" && forms.Length > 0
                    && (key != "auxiliary" || forms.All(value => value is "haben" or "sein")))
                    principal.Add(new(key, "known", forms, null));
            }
        }
        else
        {
            void Slots(JsonElement section, string mood, string tense, bool imperative = false)
            {
                if (Text(Member(section, "status")) is not ("complete" or "available")) return;
                var slots = Member(section, "forms");
                foreach (var (legacy, person, number) in imperative
                    ? new (string, string, string?)[] { ("du", "second", "singular"), ("ihr", "second", "plural"),
                        ("sie", "formal", null), ("wir", "first", "plural") }
                    : new (string, string, string?)[] { ("first_singular", "first", "singular"), ("second_singular", "second", "singular"),
                        ("third_singular", "third", "singular"), ("first_plural", "first", "plural"),
                        ("second_plural", "second", "plural"), ("third_plural", "third", "plural") })
                {
                    var forms = Texts(Member(slots, legacy));
                    if (forms.Length > 0) paradigms.Add(new(mood, tense, person, number, "known", forms, null));
                }
            }

            foreach (var (mood, tenses) in new (string, string[])[]
            {
                ("indicative", ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"]),
                ("subjunctive_i", ["present", "perfect", "future_i", "future_ii"]),
                ("subjunctive_ii", ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"])
            })
                foreach (var tense in tenses) Slots(Member(Member(root, mood), tense), mood, tense);
            Slots(Member(Member(root, "conditional"), "present"), "subjunctive_ii", "wuerde_present");
            Slots(Member(Member(root, "conditional"), "perfect"), "subjunctive_ii", "wuerde_perfect");
            Slots(Member(root, "imperative"), "imperative", "present", true);
        }

        return new(classification, principal, paradigms, []);
    }

    private static string GrammarEvidenceNote(string? existing, string evidence) => existing is null ? evidence
        : existing.Contains(evidence, StringComparison.Ordinal) ? existing : $"{existing} {evidence}";

    private static RelationDetails RelationMetadata(LexicalRelation relation)
    {
        using var document = OptionalMetadata(relation.FeaturesJson);
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object) return new(null, null);

        string? Read(string name)
        {
            var values = document.RootElement.EnumerateObject().Where(property => property.Name == name)
                .Select(property => property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null)
                .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal).ToArray();
            if (values.Length > 1) throw new DictionaryAiProviderException("unsupported_relation_context");
            var value = values.SingleOrDefault();
            return value is { Length: <= 4096 } && value == value.Trim() && !value.Any(char.IsControl) ? value : null;
        }

        return new(Read("usageNote"), Read("registerLabel"));
    }

    private static JsonDocument? OptionalMetadata(string? json)
    {
        if (json is null) return null;
        try { return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException)
        {
            // Unrecognized optional importer metadata is retained in Stamp, not sent as instructions.
            return null;
        }
    }

    private static void RejectAmbiguousMetadata(JsonElement value, string reason)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new DictionaryAiProviderException(reason);
                RejectAmbiguousMetadata(property.Value, reason);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var child in value.EnumerateArray()) RejectAmbiguousMetadata(child, reason);
    }

    private string Ref(Guid id, string prefix)
    {
        if (!references.TryGetValue(id, out var reference))
        {
            reference = $"{prefix}_{references.Count + 1}";
            references.Add(id, reference);
        }

        return reference;
    }

    private Guid Id(string reference) => references.Single(item => item.Value == reference).Key;
    private static string Kind(LexicalEntryKind value) => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
    private static string Stamp(WordLexeme lexeme) => JsonSerializer.Serialize(new
    {
        lexeme.WordId, lexeme.Word.LanguageId, lexeme.Word.NormalizedText, lexeme.PartOfSpeechId, lexeme.EntryKind,
        lexeme.LexemeKey, lexeme.FeaturesJson,
        Senses = lexeme.Senses.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.DefinitionLanguageId, item.DefinitionText, item.UsageNote, item.RegisterLabel, item.DomainLabel,
            SemanticLabels = DictionarySenseMetadata.Read(item),
            SemanticQualifiers = DictionarySenseMetadata.Qualifiers(item),
            Translations = item.Translations.OrderBy(value => value.Id).Select(value => new
            {
                value.Id, value.TranslationText, value.TargetLanguageId, value.TargetWordId, value.TargetWordLexemeId,
                value.UsageNote, value.RegisterLabel
            })
        }),
        Forms = lexeme.Forms.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.FormType, item.FormText, item.Tense, item.Mood, item.GrammaticalPerson, item.GrammaticalNumber
        }),
        Profiles = lexeme.GrammarProfiles.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.ProfileType, item.FeaturesJson, item.ConjugationClass, item.Transitivity,
            item.PrimaryAuxiliaryVerb, item.IsIrregular, item.IsReflexive, item.IsSeparable, item.Article, item.GrammaticalGender,
            item.Notes, item.CoverageStatus
        }),
        Relations = lexeme.LexicalRelations.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.SourceSenseId, item.RelationType, item.TargetText, item.TargetLanguageId, item.FeaturesJson
        }),
        Pronunciations = lexeme.Pronunciations.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.WordFormId, item.LanguageId, item.Text, item.Ipa, item.Accent, item.Region
        })
    }, Json);

    private sealed record StoredGrammar(string SchemaVersion, DictionaryAiGrammarProfile Profile,
        IReadOnlyList<GrammarContribution>? Contributions = null);
    private sealed record RelationDetails(string? UsageNote, string? RegisterLabel);
}
