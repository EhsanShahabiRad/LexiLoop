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
        if (lexeme.Senses.Any(sense => sense.DefinitionLanguageId.HasValue
            && sense.DefinitionLanguageId != lexeme.Word.LanguageId && sense.DefinitionLanguageId != reference))
        {
            throw new DictionaryAiProviderException("unsupported_language_context");
        }

        var context = new DictionaryAiEnrichmentContext(Ref(lexeme.Id, "lexeme"), lexeme.Word.Text, "verb",
            Kind(lexeme.EntryKind), lexeme.Senses.OrderBy(item => item.Id).Select(sense =>
                new DictionaryAiSenseContext(Ref(sense.Id, "sense"), sense.DefinitionText,
                    sense.DefinitionLanguageId.HasValue ? sense.DefinitionLanguageId == lexeme.Word.LanguageId ? "de" : "en" : null,
                    sense.UsageNote, sense.RegisterLabel, sense.DomainLabel,
                    sense.Translations.Where(item => item.TargetLanguageId == reference).OrderBy(item => item.Id)
                        .Select(item => new DictionaryAiTranslationContext(Ref(item.Id, "translation"), item.TranslationText,
                            "en", item.UsageNote, item.RegisterLabel)).ToArray())).ToArray());
        var component = new DictionaryAiComponentContext(context.LexemeRef, context.Lemma, "verb", context.EntryKind,
            context.Senses.Select(sense => new DictionaryAiComponentSense(sense.Reference, sense.DefinitionText,
                sense.DefinitionLanguage, sense.UsageNote, sense.RegisterLabel, sense.DomainLabel)).ToArray());
        return stage switch
        {
            "sense_inventory" => new DictionaryAiSenseInventoryRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", context),
            "translation_completion" => new DictionaryAiTranslationCompletionRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", context),
            "grammar_morphology" => new DictionaryAiGrammarRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                new(component, lexeme.Forms.OrderBy(item => item.Id).Select(item => new DictionaryAiExistingForm(Ref(item.Id, "form"),
                    new(item.FormText, item.FormType, item.Mood, item.Tense, item.GrammaticalPerson, item.GrammaticalNumber))).ToArray(),
                    lexeme.GrammarProfiles.OrderBy(item => item.Id).Select(item =>
                        new DictionaryAiExistingGrammarProfile(Ref(item.Id, "profile"), item.ProfileType, ReadGrammar(item))).ToArray())),
            "lexical_relations" => new DictionaryAiLexicalRelationsRequest(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
                new(component, lexeme.LexicalRelations.Where(item => item.SourceSenseId.HasValue && item.TargetLanguageId == lexeme.Word.LanguageId
                    && item.RelationType is "synonym" or "antonym").OrderBy(item => item.Id).Select(item =>
                        new DictionaryAiExistingRelation(Ref(item.Id, "relation"), Ref(item.SourceSenseId!.Value, "sense"),
                            item.RelationType, new(item.TargetText, "de", RelationMetadata(item).UsageNote,
                                RelationMetadata(item).RegisterLabel))).ToArray())),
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
        if (item.FeaturesJson is null)
        {
            if (item.Article is not null || item.GrammaticalGender is not null || item.ConjugationClass is not null
                || item.Transitivity is not null || item.PrimaryAuxiliaryVerb is not null || item.IsSeparable.HasValue
                || item.IsIrregular.HasValue || item.IsReflexive.HasValue)
            {
                throw new DictionaryAiProviderException("unsupported_grammar_context");
            }

            return new([], [], [], []);
        }

        try
        {
            var stored = JsonSerializer.Deserialize<StoredGrammar>(item.FeaturesJson, Json);
            if (stored?.SchemaVersion != DictionaryAiGrammarContract.SchemaVersion || stored.Profile is null)
            {
                throw new DictionaryAiProviderException("unsupported_grammar_context");
            }

            return stored.Profile with
            {
                SenseValency = stored.Profile.SenseValency.Select(value => value with
                {
                    SenseRef = Ref(Guid.Parse(value.SenseRef), "sense")
                }).ToArray()
            };
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            throw new DictionaryAiProviderException("unsupported_grammar_context");
        }
    }

    private static RelationDetails RelationMetadata(LexicalRelation relation)
    {
        if (relation.FeaturesJson is null)
        {
            return new(null, null);
        }

        try
        {
            return JsonSerializer.Deserialize<RelationDetails>(relation.FeaturesJson, Json) ?? new(null, null);
        }
        catch (JsonException)
        {
            throw new DictionaryAiProviderException("unsupported_relation_context");
        }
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
        Senses = lexeme.Senses.OrderBy(item => item.Id).Select(item => new
        {
            item.Id, item.DefinitionLanguageId, item.DefinitionText, item.UsageNote, item.RegisterLabel, item.DomainLabel,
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
            item.PrimaryAuxiliaryVerb, item.IsIrregular, item.IsReflexive, item.IsSeparable, item.Article, item.GrammaticalGender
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
