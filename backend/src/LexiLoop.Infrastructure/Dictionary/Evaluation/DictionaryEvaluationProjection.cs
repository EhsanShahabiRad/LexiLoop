using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public static class DictionaryEvaluationProjection
{
    public static async Task<IReadOnlyList<DictionaryEvaluationObservedLexeme>> ReadAsync(
        LexiLoopDbContext db, DictionaryResolutionResultDto response, CancellationToken token = default)
    {
        var ids = response.Matches.Select(item => item.Lexeme.Id).ToArray();
        var owners = await db.WordLexemes.AsNoTracking().AsSplitQuery()
            .Include(item => item.Word).Include(item => item.Senses).ThenInclude(item => item.Translations)
            .Include(item => item.GrammarProfiles).Include(item => item.Pronunciations)
            .Include(item => item.Forms)
            .Include(item => item.LexicalRelations).Include(item => item.ComponentStates)
            .Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, token);
        var parts = await db.PartsOfSpeech.ToDictionaryAsync(item => item.Id, item => item.Code, token);
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync(token);
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync(token);
        var result = new List<DictionaryEvaluationObservedLexeme>();
        foreach (var match in response.Matches)
        {
            if (!owners.TryGetValue(match.Lexeme.Id, out var owner) || owner.Word.LanguageId != german
                || owner.Word.Text != match.Word.Text)
                throw new InvalidOperationException("The response does not match a committed learning-language owner.");
            DictionaryAiGrammarProfile? grammar = null;
            foreach (var profile in owner.GrammarProfiles)
            {
                if (profile.ProfileType != "verb" || profile.FeaturesJson is null) continue;
                using var body = JsonDocument.Parse(profile.FeaturesJson);
                if (body.RootElement.GetProperty("schemaVersion").GetString() != DictionaryAiGrammarContract.SchemaVersion)
                    continue;
                if (grammar is not null) throw new InvalidOperationException("Duplicate grammar owners cannot be scored as complete.");
                grammar = body.RootElement.GetProperty("profile").Deserialize<DictionaryAiGrammarProfile>(DictionaryEvaluationReferences.Json);
            }
            string? variant = null;
            if (owner.FeaturesJson is not null)
            {
                using var body = JsonDocument.Parse(owner.FeaturesJson);
                if (body.RootElement.TryGetProperty("lexiloopIdentity", out var identity))
                    variant = identity.Deserialize<DictionaryAiLexicalIdentity>(DictionaryEvaluationReferences.Json)?.VariantCode;
            }
            var senses = owner.Senses.Select(sense => new DictionaryEvaluationObservedSense(
                sense.Id.ToString(), sense.DefinitionText,
                sense.Translations.Where(item => item.TargetLanguageId == english).Select(item => item.TranslationText).ToArray(),
                grammar?.SenseValency.SingleOrDefault(item => item.SenseRef == sense.Id.ToString()),
                owner.LexicalRelations.Where(item => item.SourceSenseId == sense.Id && item.RelationType == "synonym"
                    && item.TargetLanguageId == german).Select(item => item.TargetText).ToArray(),
                owner.LexicalRelations.Where(item => item.SourceSenseId == sense.Id && item.RelationType == "antonym"
                    && item.TargetLanguageId == german).Select(item => item.TargetText).ToArray(),
                AssessedRelations(owner, sense.Id), AssessedRelations(owner, sense.Id))
                {
                    UnverifiedRelationMetadata = owner.LexicalRelations.Where(item => item.SourceSenseId == sense.Id
                        && HasUnverifiedMetadata(item.FeaturesJson)).Select(item => item.RelationType + "/" + item.TargetText).ToArray()
                }).ToArray();
            var complete = new List<string>();
            foreach (var state in owner.ComponentStates.Where(item => item.CoverageStatus == DictionaryComponentCoverageStatus.Complete))
                complete.AddRange(state.ComponentType switch
                {
                    DictionaryComponentType.SenseInventory or DictionaryComponentType.Translations => ["sense_translation_pairs"],
                    DictionaryComponentType.GrammarMorphology => ["classification_principal_parts", "active_paradigm_applicability", "valency"],
                    DictionaryComponentType.Pronunciations => ["ipa"],
                    DictionaryComponentType.LexicalRelations => ["relations"],
                    _ => Array.Empty<string>()
                });
            result.Add(new(owner.Word.Text, owner.PartOfSpeechId.HasValue ? parts[owner.PartOfSpeechId.Value] : "unknown",
                JsonNamingPolicy.SnakeCaseLower.ConvertName(owner.EntryKind.ToString()), variant, senses, grammar,
                owner.Forms.Select(item => new DictionaryAiAtomicForm(item.FormText, item.FormType,
                    item.Mood, item.Tense, item.GrammaticalPerson, item.GrammaticalNumber)).ToArray(),
                owner.Pronunciations.Where(item => item.WordFormId is null && item.LanguageId == german && item.Ipa is not null)
                    .Select(item => item.Ipa!).ToArray(), complete.Distinct().ToArray()));
        }
        return result;
    }

    private static bool AssessedRelations(WordLexeme owner, Guid sense) => owner.ComponentStates.Any(item =>
        item.ComponentType == DictionaryComponentType.LexicalRelations
        && (item.WordSenseId == sense || item.WordSenseId is null)
        && item.CoverageStatus == DictionaryComponentCoverageStatus.Complete);

    private static bool HasUnverifiedMetadata(string? text)
    {
        if (text is null) return false;
        using var body = JsonDocument.Parse(text);
        return body.RootElement.EnumerateObject().Any(item => item.Value.ValueKind != JsonValueKind.Null);
    }
}

