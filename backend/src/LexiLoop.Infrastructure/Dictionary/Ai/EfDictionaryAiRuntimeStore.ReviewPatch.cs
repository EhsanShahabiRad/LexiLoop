using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static LexiLoop.Application.Dictionary.Review.DictionaryCorrectionReviewPatch;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static Dictionary<string, object?> ScalarRow(LexiLoopDbContext db, object entity) =>
        db.Entry(entity).Properties.OrderBy(p => p.Metadata.Name, StringComparer.Ordinal)
            .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue, StringComparer.Ordinal);

    private static IReadOnlyList<(string Kind, Guid Id, object Row)> ReviewEntities(WordLexeme owner) =>
        owner.Senses.Select(x => ("sense", x.Id, (object)x))
            .Concat(owner.Senses.SelectMany(s => s.Translations).Select(x => ("translation", x.Id, (object)x)))
            .Concat(owner.Forms.Select(x => ("form", x.Id, (object)x)))
            .Concat(owner.GrammarProfiles.Select(x => ("grammar", x.Id, (object)x)))
            .Concat(owner.Pronunciations.Select(x => ("pronunciation", x.Id, (object)x)))
            .Concat(owner.LexicalRelations.Select(x => ("relation", x.Id, (object)x))).OrderBy(x => x.Id).ToArray();

    private static object[] ReviewRows(LexiLoopDbContext db, WordLexeme owner, IReadOnlyList<DictionaryReviewPatchItem>? items = null) =>
        ReviewEntities(owner).Where(x => items is null || items.Any(i => i.TargetId == x.Id && i.Kind == x.Kind))
            .Select(x => (object)new { kind = x.Kind, id = x.Id, values = ScalarRow(db, x.Row) }).ToArray();

    private async Task<string> ReviewBaseAsync(LexiLoopDbContext db, DictionaryCorrectionProposal proposal, Guid observation,
        WordLexeme owner, string capture, IReadOnlyList<DictionaryReviewPatchItem> patch, CancellationToken token)
    {
        var (learning, reference) = await LanguagesAsync(db, token);
        if (owner.Word.LanguageId != learning || proposal.ReferenceLanguageId != reference
            || !await db.PartsOfSpeech.AnyAsync(p => p.Id == owner.PartOfSpeechId && p.Code == "verb", token))
            throw new ArgumentException("Only the approved German verb / English profile can be reviewed.");
        ValidateReviewTargets(proposal, owner, patch);
        var normalized = NormalizeCorrectionJson(capture, capture, false);
        var result = JsonSerializer.Serialize(new
        {
            schemaVersion = "lexiloop-correction-review-base-v1", proposalId = proposal.Id, observationId = observation,
            owner = normalized["owner"], referenceLanguageId = reference, profileVersion = "de-verb-v1",
            captureBase = normalized,
            componentRevisions = owner.ComponentStates.OrderBy(x => x.Id).Select(x => ScalarRow(db, x)),
            rows = ReviewRows(db, owner, patch)
        }, Json);
        await RequireCorrectionJsonSizeAsync(db, result, 131072, token);
        return result;
    }

    private static void ValidateReviewTargets(DictionaryCorrectionProposal proposal, WordLexeme owner,
        IReadOnlyList<DictionaryReviewPatchItem> patch)
    {
        using var document = JsonDocument.Parse(proposal.BaseSnapshot);
        var bindings = document.RootElement.GetProperty("targetBindings").EnumerateArray()
            .ToDictionary(x => x.GetProperty("canonicalId").GetGuid(), x => x.GetProperty("targetKind").GetString());
        var entities = ReviewEntities(owner);
        foreach (var item in patch)
        {
            if (!entities.Any(x => x.Kind == item.Kind && x.Id == item.TargetId))
                throw new ArgumentException("Target is not an existing child of this owner.");
            var dependent = item.Kind == "pronunciation" && owner.Pronunciations.Any(p => p.Id == item.TargetId
                && p.WordFormId.HasValue && patch.Any(i => i.Kind == "form" && i.TargetId == p.WordFormId));
            var allowed = item.Kind switch
            {
                "sense" => proposal.OperationKind is DictionaryCorrectionOperationKind.SenseInventory or DictionaryCorrectionOperationKind.CoreCoverage,
                "translation" => proposal.OperationKind is DictionaryCorrectionOperationKind.TranslationCompletion or DictionaryCorrectionOperationKind.CoreCoverage,
                "form" or "grammar" => proposal.OperationKind == DictionaryCorrectionOperationKind.GrammarMorphology,
                "pronunciation" => proposal.OperationKind == DictionaryCorrectionOperationKind.Pronunciation || dependent,
                "relation" => proposal.OperationKind == DictionaryCorrectionOperationKind.LexicalRelations,
                _ => false
            };
            var expectedKind = item.Kind switch { "sense" => "word_sense", "translation" => "sense_translation",
                "form" => "word_form", "grammar" => "word_grammar_profile", "relation" => "lexical_relation", _ => item.Kind };
            if (!allowed || !dependent && (!bindings.TryGetValue(item.TargetId, out var kind) || kind != expectedKind))
                throw new ArgumentException("The selected observation does not authorize this target group.");
        }
    }

    private void PreviewReviewPatch(LexiLoopDbContext db, DictionaryCorrectionProposal proposal, WordLexeme owner,
        IReadOnlyList<DictionaryReviewPatchItem> patch, bool apply, Guid source)
    {
        ValidateReviewTargets(proposal, owner, patch);
        var entities = ReviewEntities(owner).Where(e => patch.Any(i => e.Id == i.TargetId)).ToArray();
        var originals = entities.ToDictionary(e => e.Id, e => ScalarRow(db, e.Row));
        var originalKeys = entities.ToDictionary(e => e.Id, e => ReviewCollisionKey(e.Row));
        var changed = false;
        try
        {
            // Forms precede their explicit dependent pronunciations regardless of input ordering.
            foreach (var item in patch.OrderBy(x => x.Kind == "form" ? 0 : x.Kind == "pronunciation" ? 2 : 1).ThenBy(x => x.TargetId))
            {
                var entity = entities.Single(e => e.Id == item.TargetId).Row;
                var before = EditableReviewGroup(entity);
                switch (entity)
                {
                    case WordSense sense:
                        var s = Read<ReviewSense>(item);
                        if (s.DefinitionLanguage != "de") throw new ArgumentException("Definition language must be de.");
                        sense.ApplyReviewedContent(owner.Word.LanguageId, RequiredText(s.DefinitionText),
                            OptionalText(s.UsageNote), OptionalText(s.RegisterLabel), OptionalText(s.DomainLabel), source, clock.UtcNow);
                        break;
                    case SenseTranslation translation:
                        var t = Read<ReviewTranslation>(item);
                        if (t.TranslationLanguage != "en" || translation.TargetLanguageId != proposal.ReferenceLanguageId)
                            throw new ArgumentException("Translation language must be en.");
                        translation.ApplyReviewedContent(RequiredText(t.TranslationText), OptionalText(t.UsageNote),
                            OptionalText(t.RegisterLabel), source, clock.UtcNow);
                        break;
                    case WordForm form:
                        var f = Read<ReviewForm>(item);
                        if (f.GrammaticalGender is not null || f.GrammaticalCase is not null || f.Degree is not null)
                            throw new ArgumentException("Unsupported German verb form fields.");
                        var text = RequiredText(f.FormText);
                        if (form.FormText != text && owner.Pronunciations.Any(p => p.WordFormId == form.Id
                            && !patch.Any(i => i.Kind == "pronunciation" && i.TargetId == p.Id)))
                            throw new ArgumentException("Every linked pronunciation needs an explicit dependent patch.");
                        new DictionaryAiGrammarContract(OpenAiDictionaryPolicy.ComponentLimits(), ["de", "en"], ["verb"])
                            .ValidateReviewedForm(new(text, form.FormType, f.Mood, f.Tense, f.GrammaticalPerson, f.GrammaticalNumber));
                        form.ApplyReviewedContent(text, f.Tense, f.Mood, f.GrammaticalPerson, f.GrammaticalNumber,
                            null, null, null, OptionalText(f.GrammarNote), source, clock.UtcNow);
                        break;
                    case WordGrammarProfile grammar:
                        var g = Read<ReviewGrammar>(item);
                        ValidateReviewGrammarScalars(g);
                        var json = ReviewGrammarJson(grammar, g.Data, source);
                        grammar.ApplyReviewedContent(g.PrimaryAuxiliaryVerb, g.IsIrregular, g.IsReflexive, g.IsSeparable,
                            g.Transitivity, g.ConjugationClass, OptionalText(g.Notes), json, source, clock.UtcNow);
                        // Uses the existing typed German slot/valency/variant and scalar consistency checks.
                        var projectedGrammar = ReadGrammar(grammar);
                        var identity = ReadIdentity(owner);
                        if (identity is not null)
                        {
                            var separable = identity.VariantCode == "separable_prefix_stress";
                            if (g.IsSeparable.HasValue && g.IsSeparable != separable
                                || projectedGrammar.Classification.Any(v => v.Key == "separability"
                                    && v.AssessmentStatus == "known"
                                    && (v.Values.Count != 1 || v.Values[0] != (separable ? "separable" : "non_separable"))))
                                throw new ArgumentException("Reviewed grammar conflicts with the canonical lexical variant.");
                        }
                        break;
                    case Pronunciation pronunciation:
                        var p = Read<ReviewPronunciation>(item);
                        if (pronunciation.LanguageId != owner.Word.LanguageId) throw new ArgumentException("Pronunciation language mismatch.");
                        var expected = pronunciation.WordFormId is null ? owner.Word.Text
                            : owner.Forms.Single(f => f.Id == pronunciation.WordFormId).FormText;
                        if (Word.Normalize(RequiredText(p.Text)) != Word.Normalize(expected))
                            throw new ArgumentException("Pronunciation text must match its resulting bound form or lemma.");
                        new DictionaryAiPronunciationContract(OpenAiDictionaryPolicy.ComponentLimits(), 256,
                            OpenAiDictionaryPolicy.IpaLetters, ["de", "en"], ["verb"]).ValidateReviewedIpa(RequiredText(p.Ipa));
                        pronunciation.ApplyReviewedContent(RequiredText(p.Text), RequiredText(p.Ipa),
                            OptionalText(p.Accent), OptionalText(p.Region), source, clock.UtcNow);
                        break;
                    case LexicalRelation relation:
                        if (relation.TargetLanguageId != owner.Word.LanguageId) throw new ArgumentException("Relation language must be de.");
                        relation.ApplyReviewedContent(RequiredText(Read<ReviewRelation>(item).TargetText), source, clock.UtcNow);
                        break;
                }
                if (JsonNode.DeepEquals(JsonSerializer.SerializeToNode(before, Json),
                    JsonSerializer.SerializeToNode(EditableReviewGroup(entity), Json)))
                    throw new ArgumentException("Every patch item must make an actual normalized content change.");
                changed = true;
            }
            ValidateReviewCollisions(owner, originalKeys);
        }
        finally
        {
            if (!apply || !changed)
                foreach (var e in entities)
                {
                    db.Entry(e.Row).CurrentValues.SetValues(originals[e.Id]);
                    db.Entry(e.Row).State = EntityState.Unchanged;
                }
        }
    }

    private object EditableReviewGroup(object entity) => entity switch
    {
        WordSense x => new ReviewSense(x.DefinitionText!, x.DefinitionLanguageId == x.WordLexeme.Word.LanguageId
            ? "de" : "other", x.UsageNote, x.RegisterLabel, x.DomainLabel),
        SenseTranslation x => new ReviewTranslation(x.TranslationText, "en", x.UsageNote, x.RegisterLabel),
        WordForm x => new ReviewForm(x.FormText, x.Tense, x.Mood, x.GrammaticalPerson, x.GrammaticalNumber,
            x.GrammaticalGender, x.GrammaticalCase, x.Degree, x.GrammarNote),
        WordGrammarProfile x => new ReviewGrammar(x.PrimaryAuxiliaryVerb, x.IsIrregular, x.IsReflexive, x.IsSeparable,
            x.Transitivity, x.ConjugationClass, x.Notes, ReviewRawGrammar(x)),
        Pronunciation x => new ReviewPronunciation(x.Text, x.Ipa!, x.Accent, x.Region),
        LexicalRelation x => new ReviewRelation(x.TargetText),
        _ => throw new ArgumentException("Unsupported review group.")
    };

    private static DictionaryAiGrammarProfile ReviewRawGrammar(WordGrammarProfile x)
    {
        if (x.FeaturesJson is null) return new([], [], [], []);
        using var doc = JsonDocument.Parse(x.FeaturesJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Grammar metadata is unavailable.");
        RejectAmbiguousMetadata(doc.RootElement, "unsupported_grammar_context");
        if (doc.RootElement.TryGetProperty("schemaVersion", out var version)
            && version.GetString() == DictionaryAiGrammarContract.SchemaVersion)
            return doc.RootElement.GetProperty("profile").Deserialize<DictionaryAiGrammarProfile>(Json)
                ?? throw new ArgumentException("Typed grammar is unavailable.");
        return ReadLegacyGrammar(x.ProfileType, doc.RootElement);
    }

    private string? ReviewGrammarJson(WordGrammarProfile x, DictionaryAiGrammarProfile? data, Guid source)
    {
        var old = ReviewRawGrammar(x);
        data ??= old;
        var owner = x.WordLexeme;
        var local = data with { SenseValency = data.SenseValency.Select(v =>
        {
            if (v is null || !Guid.TryParseExact(v.SenseRef, "D", out var id) || !owner.Senses.Any(s => s.Id == id))
                throw new ArgumentException("Grammar valency requires an existing same-owner sense UUID.");
            return v with { SenseRef = Ref(id, "sense") };
        }).ToArray() };
        new DictionaryAiGrammarContract(OpenAiDictionaryPolicy.ComponentLimits(), ["de", "en"], ["verb"])
            .ValidateRequest(new(owner.Word.Text, "de", "de", "en", "de-verb-v1",
                new(new(Ref(owner.Id, "lexeme"), owner.Word.Text, "verb", Kind(owner.EntryKind),
                    owner.Senses.Select(s => new DictionaryAiComponentSense(Ref(s.Id, "sense"), null, null, null, null, null)).ToArray()),
                    [], [new(Ref(x.Id, "profile"), x.ProfileType, local)])));
        static string Slot(DictionaryAiActiveParadigmSlot s) => s.Mood + "/" + s.Tense + "/" + s.Person + "/" + s.Number;
        static void Same(IEnumerable<string> a, IEnumerable<string> b)
        {
            if (!a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal)))
                throw new ArgumentException("Review cannot add or delete grammar keys, slots or sense bindings.");
        }
        Same(old.Classification.Select(f => f.Key), data.Classification.Select(f => f.Key));
        Same(old.PrincipalParts.Select(f => f.Key), data.PrincipalParts.Select(f => f.Key));
        Same(old.ActiveParadigms.Select(Slot), data.ActiveParadigms.Select(Slot));
        Same(old.SenseValency.Select(v => v.SenseRef), data.SenseValency.Select(v => v.SenseRef));
        foreach (var v in data.SenseValency)
            if (!Guid.TryParseExact(v.SenseRef, "D", out var id) || !x.WordLexeme.Senses.Any(s => s.Id == id))
                throw new ArgumentException("Grammar valency requires an existing same-owner sense UUID.");
        var node = x.FeaturesJson is null ? new JsonObject() : JsonNode.Parse(x.FeaturesJson)!.AsObject();
        var contributions = node["contributions"] is null ? new JsonArray() : node["contributions"]!.DeepClone().AsArray();
        contributions.Add(JsonSerializer.SerializeToNode(new GrammarContribution(source, data), Json));
        node["schemaVersion"] = DictionaryAiGrammarContract.SchemaVersion;
        node["profile"] = JsonSerializer.SerializeToNode(data, Json);
        node["contributions"] = contributions;
        return node.ToJsonString(Json);
    }

    private static void ValidateReviewGrammarScalars(ReviewGrammar x)
    {
        if (x.PrimaryAuxiliaryVerb is not (null or "haben" or "sein")
            || x.Transitivity is not (null or "transitive" or "intransitive" or "ditransitive" or "ambitransitive" or "impersonal" or "copular" or "unknown")
            || x.ConjugationClass is not (null or "weak" or "strong" or "mixed" or "irregular"))
            throw new ArgumentException("Unsupported German verb grammar classification.");
    }

    private static object? ReviewCollisionKey(object row) => row switch
    {
        SenseTranslation t => (t.SenseId, t.TargetLanguageId, t.NormalizedTranslationText),
        WordForm f => (f.WordLexemeId, f.FormType, f.NormalizedFormText, f.Mood, f.Tense, f.GrammaticalPerson, f.GrammaticalNumber),
        Pronunciation p => (p.WordLexemeId, p.WordFormId, p.NormalizedText,
            p.Ipa?.Trim().Trim('/', '[', ']').Normalize(System.Text.NormalizationForm.FormD), p.Accent, p.Region),
        LexicalRelation r => (r.SourceWordLexemeId, r.SourceSenseId, r.RelationType, r.TargetLanguageId, r.NormalizedTargetText),
        _ => null
    };

    private static void ValidateReviewCollisions(WordLexeme owner, IReadOnlyDictionary<Guid, object?> originalKeys)
    {
        var rows = ReviewEntities(owner);
        foreach (var row in rows.Where(r => originalKeys.ContainsKey(r.Id)))
        {
            var after = ReviewCollisionKey(row.Row);
            if (after is null || Equals(originalKeys[row.Id], after)) continue;
            if (rows.Any(other => other.Id != row.Id && other.Kind == row.Kind && Equals(ReviewCollisionKey(other.Row), after)))
                throw new ArgumentException("The projected patch introduces a collision with an existing row.");
        }
    }

    private static void InvalidateReviewComponents(LexiLoopDbContext db, WordLexeme owner,
        IReadOnlyList<DictionaryReviewPatchItem> patch, DateTime now)
    {
        void Ensure(DictionaryComponentType type, Guid? sense = null, Guid? reference = null)
        {
            if (owner.ComponentStates.Any(s => s.ComponentType == type && s.WordSenseId == sense
                && s.ReferenceLanguageId == reference)) return;
            db.DictionaryComponentStates.Add(owner.AddComponentState(type, DictionaryComponentCoverageStatus.Partial,
                DictionaryComponentReviewStatus.Unreviewed, type == DictionaryComponentType.SenseDefinitions ? "reference-definition-v1" : "de-verb-v1",
                sense.HasValue ? owner.Senses.Single(s => s.Id == sense) : null, reference));
        }
        foreach (var item in patch)
            switch (item.Kind)
            {
                case "sense":
                    Ensure(DictionaryComponentType.SenseInventory);
                    Ensure(DictionaryComponentType.GrammarMorphology);
                    Ensure(DictionaryComponentType.LexicalRelations, item.TargetId);
                    foreach (var definition in owner.Senses.Single(s => s.Id == item.TargetId).Definitions)
                        Ensure(DictionaryComponentType.SenseDefinitions, item.TargetId, definition.LanguageId);
                    break;
                case "translation":
                    var translation = owner.Senses.SelectMany(s => s.Translations).Single(t => t.Id == item.TargetId);
                    Ensure(DictionaryComponentType.Translations, translation.SenseId, translation.TargetLanguageId);
                    if (owner.Senses.Single(s => s.Id == translation.SenseId).Definitions.Any(d => d.LanguageId == translation.TargetLanguageId))
                        Ensure(DictionaryComponentType.SenseDefinitions, translation.SenseId, translation.TargetLanguageId);
                    break;
                case "form":
                case "grammar":
                    Ensure(DictionaryComponentType.GrammarMorphology);
                    Ensure(DictionaryComponentType.Pronunciations);
                    break;
                case "pronunciation": Ensure(DictionaryComponentType.Pronunciations); break;
                case "relation": Ensure(DictionaryComponentType.LexicalRelations,
                    owner.LexicalRelations.Single(r => r.Id == item.TargetId).SourceSenseId); break;
            }
        foreach (var state in owner.ComponentStates)
        {
            var direct = patch.Any(item => item.Kind switch
            {
                "sense" => state.ComponentType == DictionaryComponentType.SenseInventory,
                "translation" => state.ComponentType == DictionaryComponentType.Translations
                    && state.WordSenseId == owner.Senses.Single(s => s.Translations.Any(t => t.Id == item.TargetId)).Id
                    && state.ReferenceLanguageId == owner.Senses.SelectMany(s => s.Translations).Single(t => t.Id == item.TargetId).TargetLanguageId,
                "form" or "grammar" => state.ComponentType == DictionaryComponentType.GrammarMorphology,
                "pronunciation" => state.ComponentType == DictionaryComponentType.Pronunciations,
                "relation" => state.ComponentType == DictionaryComponentType.LexicalRelations
                    && state.WordSenseId == owner.LexicalRelations.Single(r => r.Id == item.TargetId).SourceSenseId,
                _ => false
            });
            var dependent = patch.Any(i => i.Kind == "sense"
                    && state.ComponentType is DictionaryComponentType.GrammarMorphology or DictionaryComponentType.LexicalRelations
                || i.Kind is "form" or "grammar" && state.ComponentType == DictionaryComponentType.Pronunciations);
            var definitionDependent = state.ComponentType == DictionaryComponentType.SenseDefinitions && patch.Any(i =>
                i.Kind == "sense" && state.WordSenseId == i.TargetId || i.Kind == "translation"
                    && owner.Senses.SelectMany(s => s.Translations).Any(t => t.Id == i.TargetId
                        && t.SenseId == state.WordSenseId && t.TargetLanguageId == state.ReferenceLanguageId));
            if (direct || dependent || definitionDependent) state.InvalidateAfterReviewedChange(direct, now);
        }
    }
}
