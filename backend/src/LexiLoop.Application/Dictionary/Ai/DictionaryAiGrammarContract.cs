using static LexiLoop.Application.Dictionary.Ai.DictionaryAiComponentContractGuard;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiGrammarContract
{
    public const string SchemaVersion = "lexiloop-ai-grammar-morphology-v1";
    public void ValidateReviewedForm(DictionaryAiAtomicForm form) => ValidateForm(form);

    private readonly DictionaryAiComponentContractGuard guard;

    public DictionaryAiGrammarContract(
        DictionaryAiComponentLimits limits,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        guard = new(limits, supportedLanguageCodes, supportedPartOfSpeechCodes);
    }

    public void ValidateRequest(DictionaryAiGrammarRequest request)
    {
        if (request is null || request.ExistingData is null)
        {
            throw Reject("invalid_request");
        }

        var context = request.ExistingData;
        var references = guard.ValidateContext(request.QueryText, request.QueryLanguage,
            request.LearningLanguage, request.ReferenceLanguage, request.CompletenessProfileVersion, context.Lexeme);
        if (request.LearningLanguage != "de" || context.Lexeme.PartOfSpeechCode != "verb"
            || context.Forms is null || context.GrammarProfiles is null
            || context.Forms.Count > guard.Limits.MaxForms
            || context.GrammarProfiles.Count > guard.Limits.MaxProfiles)
        {
            throw Reject("invalid_request");
        }

        var senses = context.Lexeme.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        foreach (var form in context.Forms)
        {
            if (form is null || !IsReference(form.Reference) || !references.Add(form.Reference))
            {
                throw Reject("invalid_request");
            }

            ValidateExistingForm(form.Form);
        }

        long slots = 0;
        foreach (var profile in context.GrammarProfiles)
        {
            if (profile is null || !IsReference(profile.Reference) || !references.Add(profile.Reference)
                || !IsIdentifier(profile.ProfileType))
            {
                throw Reject("invalid_request");
            }

            ValidateProfile(profile.Data, senses);
            slots += profile.Data.ActiveParadigms.Count;
        }

        if (slots > guard.Limits.MaxParadigmSlots)
        {
            throw Reject("grammar_limit");
        }
    }

    public DictionaryAiGrammarResult ReadResponse(DictionaryAiGrammarRequest request, string responseJson)
    {
        ValidateRequest(request);
        var result = guard.ReadJson<DictionaryAiGrammarResult>(responseJson);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateResult(DictionaryAiGrammarRequest request, DictionaryAiGrammarResult result)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != request.Stage
            || result.CorrectionProposals is null)
        {
            throw Reject("invalid_response");
        }

        if (result.Status != "completed")
        {
            ValidateFailure(result.Status, result.ReasonCode, result.Data, result.CorrectionProposals);
            return;
        }

        var data = result.Data;
        var context = request.ExistingData;
        if (result.ReasonCode is not null || data is null || data.AcceptedFormRefs is null
            || data.AcceptedGrammarProfileRefs is null || data.AtomicForms is null
            || (long)context.Forms.Count + data.AtomicForms.Count > guard.Limits.MaxForms)
        {
            throw Reject("invalid_response");
        }

        var formRefs = context.Forms.Select(form => form.Reference).ToHashSet(StringComparer.Ordinal);
        var profileRefs = context.GrammarProfiles.Select(profile => profile.Reference).ToHashSet(StringComparer.Ordinal);
        if (data.AcceptedFormRefs.Any(reference => reference is null || !formRefs.Contains(reference))
            || data.AcceptedGrammarProfileRefs.Any(reference => reference is null || !profileRefs.Contains(reference)))
        {
            throw Reject("invalid_references");
        }

        guard.ValidateAccounting(formRefs.Concat(profileRefs).ToHashSet(StringComparer.Ordinal),
            data.AcceptedFormRefs.Concat(data.AcceptedGrammarProfileRefs).ToArray(),
            result.CorrectionProposals, request.LearningLanguage, "grammar_mismatch", false);

        if (context.Forms.Any(form => data.AcceptedFormRefs.Contains(form.Reference)
            && !HasSupportedSlotCompletion(form.Form)))
            throw Reject("correction_required");

        var senses = context.Lexeme.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        ValidateProfile(data.Additions, senses);
        var forms = context.Forms.Select(form => FormKey(form.Form)).ToHashSet();
        foreach (var form in data.AtomicForms)
        {
            ValidateForm(form);
            if (!forms.Add(FormKey(form)))
            {
                throw Reject("duplicate_form");
            }
        }

        var profiles = context.GrammarProfiles.Select(profile => profile.Data).ToArray();
        if (profiles.Sum(profile => (long)profile.ActiveParadigms.Count)
            + data.Additions.ActiveParadigms.Count > guard.Limits.MaxParadigmSlots)
        {
            throw Reject("grammar_limit");
        }

        EnsureNewKeys(profiles.SelectMany(profile => profile.Classification).Select(feature => feature.Key),
            data.Additions.Classification.Select(feature => feature.Key));
        EnsureNewKeys(profiles.SelectMany(profile => profile.PrincipalParts).Select(feature => feature.Key),
            data.Additions.PrincipalParts.Select(feature => feature.Key));
        EnsureNewKeys(profiles.SelectMany(profile => profile.ActiveParadigms).Select(SlotKey),
            data.Additions.ActiveParadigms.Select(SlotKey));
        EnsureNewKeys(profiles.SelectMany(profile => profile.SenseValency).Select(valency => valency.SenseRef),
            data.Additions.SenseValency.Select(valency => valency.SenseRef));
    }

    public static bool IsSupportedSlot(string? mood, string? tense, string? person, string? number) => IsSlot(mood, tense, person, number);

    internal void ValidateSectionData(DictionaryAiGrammarContext context, DictionaryAiGrammarData data)
    {
        ValidateProfile(data.Additions, context.Lexeme.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal));
        foreach (var form in data.AtomicForms) ValidateForm(form);
    }

    private void ValidateProfile(DictionaryAiGrammarProfile profile, HashSet<string> senses)
    {
        if (profile is null || profile.Classification is null || profile.PrincipalParts is null
            || profile.ActiveParadigms is null || profile.SenseValency is null
            || profile.Classification.Count > 5 || profile.PrincipalParts.Count > 5
            || profile.ActiveParadigms.Count > guard.Limits.MaxParadigmSlots
            || profile.SenseValency.Count > senses.Count)
        {
            throw Reject("invalid_grammar");
        }

        var classificationKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var feature in profile.Classification)
        {
            ValidateFeature(feature, false);
            if (!classificationKeys.Add(feature.Key))
            {
                throw Reject("duplicate_grammar");
            }
        }

        var principalKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var feature in profile.PrincipalParts)
        {
            ValidateFeature(feature, true);
            if (!principalKeys.Add(feature.Key))
            {
                throw Reject("duplicate_grammar");
            }
        }

        var slots = new HashSet<(string Mood, string Tense, string Person, string? Number)>();
        foreach (var slot in profile.ActiveParadigms)
        {
            if (slot is null || !IsSlot(slot.Mood, slot.Tense, slot.Person, slot.Number))
            {
                throw new DictionaryAiContractException("invalid_paradigm", "grammar_paradigm_slot");
            }

            ValidateAssessment(slot.AssessmentStatus, slot.Forms, slot.Note);
            if (!slots.Add(SlotKey(slot)))
            {
                throw Reject("duplicate_grammar");
            }
        }

        var valencySenses = new HashSet<string>(StringComparer.Ordinal);
        foreach (var valency in profile.SenseValency)
        {
            ValidateValency(valency, senses);
            if (!valencySenses.Add(valency.SenseRef))
            {
                throw Reject("duplicate_grammar");
            }
        }
    }

    private void ValidateFeature(DictionaryAiGrammarFeature feature, bool principalPart)
    {
        if (feature is null)
        {
            throw Reject("invalid_grammar");
        }

        ValidateAssessment(feature.AssessmentStatus, feature.Values, feature.Note);
        var allowedValues = feature.Key switch
        {
            "conjugation_class" when !principalPart => new[] { "weak", "strong", "mixed", "irregular" },
            "separability" when !principalPart => ["separable", "non_separable", "context_dependent"],
            "reflexivity" when !principalPart => ["reflexive", "non_reflexive", "optional_reflexive"],
            "auxiliary_selection" when !principalPart => ["haben", "sein"],
            "verb_kind" when !principalPart =>
                ["lexical", "modal", "auxiliary", "copular", "preterite_present", "impersonal", "defective"],
            "auxiliary" when principalPart => ["haben", "sein"],
            "infinitive" or "present_3sg" or "preterite" or "past_participle" when principalPart => [],
            _ => null
        };
        if (allowedValues is null
            || (!principalPart && feature.Key is "conjugation_class" or "separability" or "reflexivity"
                && feature.Values.Count > 1)
            || (feature.Key is "auxiliary" or "auxiliary_selection" && feature.Values.Count > 2)
            || (allowedValues.Length > 0
                && feature.Values.Any(value => !allowedValues.Contains(value, StringComparer.Ordinal))))
        {
            throw Reject("invalid_grammar");
        }
    }

    private void ValidateAssessment(string status, IReadOnlyList<string> values, string? note)
    {
        if (values is null || values.Count > guard.Limits.MaxAlternatives || !guard.IsOptionalText(note)
            || status is not ("known" or "unknown" or "not_applicable")
            || (status == "known" ? values.Count == 0 : values.Count != 0)
            || (status == "not_applicable" && note is null))
        {
            throw Reject("invalid_grammar");
        }

        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (!guard.IsText(value) || !identities.Add(Identity(value)))
            {
                throw Reject("invalid_grammar");
            }
        }
    }

    private void ValidateExistingForm(DictionaryAiAtomicForm form)
    {
        if (form is null || !guard.IsText(form.FormText) || !IsIdentifier(form.FormType)
            || form.Mood is not (null or "indicative" or "subjunctive_i" or "subjunctive_ii" or "imperative")
            || form.Tense is not (null or "present" or "preterite" or "perfect" or "pluperfect" or "future_i" or "future_ii" or "wuerde_present" or "wuerde_perfect")
            || form.Person is not (null or "first" or "second" or "third" or "formal")
            || form.Number is not (null or "singular" or "plural"))
            throw Reject("invalid_form");
    }

    private static bool HasSupportedSlotCompletion(DictionaryAiAtomicForm form)
    {
        if (form.Mood is null && form.Tense is null && form.Person is null && form.Number is null) return true;
        // Partial and contradictory imported evidence reaches review unchanged; a contradiction cannot be accepted.
        foreach (var mood in new[] { "indicative", "subjunctive_i", "subjunctive_ii", "imperative" })
        foreach (var tense in new[] { "present", "preterite", "perfect", "pluperfect", "future_i", "future_ii", "wuerde_present", "wuerde_perfect" })
        foreach (var person in new[] { "first", "second", "third", "formal" })
        foreach (var number in new string?[] { "singular", "plural", null })
            if ((form.Mood is null || form.Mood == mood) && (form.Tense is null || form.Tense == tense)
                && (form.Person is null || form.Person == person) && (form.Number is null || form.Number == number)
                && IsSlot(mood, tense, person, number)) return true;
        return false;
    }

    private void ValidateForm(DictionaryAiAtomicForm form)
    {
        GrammarRule(form is not null && guard.IsText(form.FormText), "invalid_form", "grammar_atomic_text");
        GrammarRule(!form.FormText.Any(char.IsWhiteSpace), "invalid_form", "grammar_atomic_whitespace");
        GrammarRule(IsIdentifier(form.FormType), "invalid_form", "grammar_atomic_type");

        var hasSlot = form.Mood is not null || form.Tense is not null || form.Person is not null || form.Number is not null;
        if (hasSlot && !IsSlot(form.Mood, form.Tense, form.Person, form.Number))
        {
            throw new DictionaryAiContractException("invalid_form", "grammar_atomic_slot");
        }
    }

    private void ValidateValency(DictionaryAiSenseValency valency, HashSet<string> senses)
    {
        GrammarRule(valency is not null, "invalid_valency", "grammar_valency_shape");
        GrammarRule(valency.SenseRef is not null && senses.Contains(valency.SenseRef), "invalid_valency", "grammar_valency_sense_ref");
        GrammarRule(valency.AssessmentStatus is "known" or "unknown" or "not_applicable", "invalid_valency", "grammar_valency_assessment");
        GrammarRule(valency.Auxiliaries is not null && valency.Auxiliaries.Count <= guard.Limits.MaxAlternatives
            && valency.Complements is not null && valency.Complements.Count <= guard.Limits.MaxComplements,
            "invalid_valency", "grammar_valency_collections");
        GrammarRule(valency.Auxiliaries.All(auxiliary => auxiliary is "haben" or "sein")
            && valency.Auxiliaries.Distinct(StringComparer.Ordinal).Count() == valency.Auxiliaries.Count,
            "invalid_valency", "grammar_valency_auxiliaries");
        GrammarRule(guard.IsOptionalText(valency.Note) && (valency.AssessmentStatus != "not_applicable" || valency.Note is not null),
            "invalid_valency", "grammar_valency_note");

        if (valency.AssessmentStatus != "known")
        {
            if (valency.Transitivity is not null || valency.Auxiliaries.Count != 0 || valency.Complements.Count != 0)
            {
                throw new DictionaryAiContractException("invalid_valency", "grammar_valency_unassessed_content");
            }

            return;
        }

        if (valency.Transitivity is not ("intransitive" or "transitive" or "ditransitive"
            or "ambitransitive" or "impersonal" or "copular"))
        {
            throw new DictionaryAiContractException("invalid_valency", "grammar_valency_transitivity");
        }

        var complements = new HashSet<DictionaryAiComplement>();
        foreach (var complement in valency.Complements)
        {
            if (complement is null || complement.Requirement is not ("required" or "optional" or "unknown")
                || !guard.IsOptionalText(complement.Preposition) || !guard.IsOptionalText(complement.Pattern))
            {
                throw new DictionaryAiContractException("invalid_valency", "grammar_complement_fields");
            }

            var valid = complement.Kind switch
            {
                "object" => complement.Case is "accusative" or "dative" or "genitive"
                    && complement.Preposition is null,
                "prepositional_object" => complement.Case is "accusative" or "dative" or "genitive"
                    && complement.Preposition is not null && !complement.Preposition.Any(char.IsWhiteSpace),
                "reflexive_pronoun" => complement.Case is "accusative" or "dative"
                    && complement.Preposition is null,
                "clause" or "infinitive" => complement.Case is null
                    && complement.Preposition is null && complement.Pattern is not null,
                "predicative" => complement.Case is null or "nominative"
                    && complement.Preposition is null && complement.Pattern is not null,
                _ => false
            };
            GrammarRule(valid, "invalid_valency", "grammar_complement_shape");
            if (!complements.Add(complement with
                {
                    Preposition = complement.Preposition is null ? null : Identity(complement.Preposition),
                    Pattern = complement.Pattern is null ? null : Identity(complement.Pattern)
                }))
            {
                throw new DictionaryAiContractException("invalid_valency", "grammar_complement_duplicate");
            }
        }
    }

    private static void GrammarRule([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid, string code, string rule)
    {
        if (!valid) throw new DictionaryAiContractException(code, rule);
    }

    private static bool IsSlot(string? mood, string? tense, string? person, string? number)
    {
        if (mood == "imperative")
        {
            return tense == "present" && ((person == "formal" && number is null)
                || (person == "second" && number is "singular" or "plural")
                || (person == "first" && number == "plural"));
        }

        if (person is not ("first" or "second" or "third") || number is not ("singular" or "plural"))
        {
            return false;
        }

        return mood switch
        {
            "indicative" => tense is "present" or "preterite" or "perfect" or "pluperfect" or "future_i" or "future_ii",
            "subjunctive_i" => tense is "present" or "perfect" or "future_i" or "future_ii",
            "subjunctive_ii" => tense is "preterite" or "pluperfect" or "wuerde_present" or "wuerde_perfect",
            _ => false
        };
    }

    private static (string Type, string Text) FormKey(DictionaryAiAtomicForm form) =>
        (form.FormType, Identity(form.FormText));

    private static (string Mood, string Tense, string Person, string? Number) SlotKey(DictionaryAiActiveParadigmSlot slot) =>
        (slot.Mood, slot.Tense, slot.Person, slot.Number);

    private static void EnsureNewKeys<TKey>(IEnumerable<TKey> existing, IEnumerable<TKey> additions) where TKey : notnull
    {
        var keys = existing.ToHashSet();
        if (additions.Any(key => !keys.Add(key)))
        {
            throw Reject("existing_grammar_conflict");
        }
    }
}
