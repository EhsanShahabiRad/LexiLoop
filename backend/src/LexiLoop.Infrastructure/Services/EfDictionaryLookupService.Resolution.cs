using System.Data.Common;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed partial class EfDictionaryLookupService : IDictionaryResolutionStore
{
    public async Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(
        DictionaryResolutionQuery query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var learningLanguage = await GetLanguageAsync(query.LearningLanguage, cancellationToken);
            var referenceLanguage = await GetLanguageAsync(query.ReferenceLanguage, cancellationToken);
            var identityText = Word.Normalize(query.Text);
            var searchText = Word.NormalizeSearch(query.Text);
            var reverseQuery = query.QueryLanguage == query.ReferenceLanguage;
            var candidates = reverseQuery
                ? await GetReferenceCandidatesAsync(learningLanguage.Id, referenceLanguage.Id, searchText, cancellationToken)
                : await GetLookupCandidatesAsync(learningLanguage.Id, identityText, searchText, cancellationToken);
            if (candidates.Count == 0)
            {
                return [];
            }

            var ids = candidates.Select(candidate => candidate.WordLexemeId).ToArray();
            var graphs = await GetLexemeGraphsAsync(ids, referenceLanguage.Id, cancellationToken);
            var lookup = await ToLookupResultAsync(identityText, learningLanguage, referenceLanguage,
                candidates, graphs, new HashSet<Guid>(), cancellationToken);
            var states = await dbContext.DictionaryComponentStates.AsNoTracking()
                .Where(state => ids.Contains(state.WordLexemeId)
                    && (state.ReferenceLanguageId == null || state.ReferenceLanguageId == referenceLanguage.Id))
                .ToArrayAsync(cancellationToken);
            var relations = await dbContext.LexicalRelations.AsNoTracking()
                .Where(relation => ids.Contains(relation.SourceWordLexemeId)
                    && relation.TargetLanguageId == learningLanguage.Id)
                .OrderBy(relation => relation.DisplayOrder).ThenBy(relation => relation.Id)
                .ToArrayAsync(cancellationToken);

            var definitionJobs = await (from job in dbContext.DictionaryQueryJobs.AsNoTracking()
                join operation in dbContext.DictionaryQueryOperations.AsNoTracking() on job.OperationId equals operation.Id
                where job.SchemaVersion == "lexiloop-ai-sense-details-v3" && job.WordSenseId != null
                    && job.WordLexemeId != null && ids.Contains(job.WordLexemeId.Value)
                    && operation.ReferenceLanguageId == referenceLanguage.Id
                orderby job.CreatedAtUtc descending, job.Id descending
                select new { SenseId = job.WordSenseId!.Value, job.State, job.LastFailureCode, operation.ExpiresAtUtc })
                .ToArrayAsync(cancellationToken);
            var definitionStatuses = definitionJobs.GroupBy(j => j.SenseId).ToDictionary(g => g.Key, g =>
            {
                var job = g.First();
                return job.State is DictionaryQueryJobState.Pending or DictionaryQueryJobState.InProgress or DictionaryQueryJobState.WaitingExternal
                    && job.ExpiresAtUtc > query.UtcNow ? "pending"
                    : job.LastFailureCode is "pending_review" or "correction_required" ? "needs_review"
                    : job.State is DictionaryQueryJobState.Failed or DictionaryQueryJobState.Cancelled
                        || job.State is not DictionaryQueryJobState.Completed ? "unavailable" : "missing";
            });

            return lookup.Matches
                .Where(match => !string.IsNullOrWhiteSpace(match.Lexeme.PartOfSpeechCode))
                .Select(match => ToResolutionMatch(match, states, relations, learningLanguage, referenceLanguage, query, reverseQuery, definitionStatuses))
                .Where(match => match.Lexeme.Senses.Count > 0)
                .ToArray();
        }
        catch (DbException)
        {
            throw new DictionaryResolutionUnavailableException();
        }
        catch (TimeoutException)
        {
            throw new DictionaryResolutionUnavailableException();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DictionaryResolutionUnavailableException();
        }
    }

    private async Task<IReadOnlyList<LookupCandidate>> GetReferenceCandidatesAsync(
        Guid learningLanguageId,
        Guid referenceLanguageId,
        string searchText,
        CancellationToken cancellationToken)
    {
        var ids = await GetReferenceCandidateIds(learningLanguageId, referenceLanguageId, searchText)
            .ToArrayAsync(cancellationToken);
        return ids.Select(id => new LookupCandidate(id)).ToArray();
    }

    private IQueryable<Guid> GetReferenceCandidateIds(Guid learningLanguageId, Guid referenceLanguageId, string searchText)
    {
        var matchingLexemes = dbContext.WordLexemes.Where(lexeme =>
                lexeme.Word.LanguageId == referenceLanguageId && lexeme.Word.SearchText == searchText)
            .Select(lexeme => lexeme.Id)
            .Union(dbContext.WordForms.Where(form => form.WordLexeme.Word.LanguageId == referenceLanguageId
                && form.SearchText == searchText).Select(form => form.WordLexemeId));
        var matchingWords = dbContext.Words.Where(word =>
                word.LanguageId == referenceLanguageId && word.SearchText == searchText).Select(word => word.Id)
            .Union(dbContext.WordForms.Where(form => form.WordLexeme.Word.LanguageId == referenceLanguageId
                && form.SearchText == searchText).Select(form => form.WordLexeme.WordId));
        return dbContext.SenseTranslations.AsNoTracking()
            .Where(translation => translation.TargetLanguageId == referenceLanguageId
                && translation.Sense.WordLexeme.Word.LanguageId == learningLanguageId
                && (translation.SearchTranslationText == searchText
                    || (translation.TargetWordLexemeId.HasValue
                        && matchingLexemes.Contains(translation.TargetWordLexemeId.Value))
                    || (!translation.TargetWordLexemeId.HasValue && translation.TargetWordId.HasValue
                        && matchingWords.Contains(translation.TargetWordId.Value))))
            .Select(translation => translation.Sense.WordLexemeId)
            .Distinct();
    }

    private static DictionaryResolutionMatchDto ToResolutionMatch(
        DictionaryLexemeMatchDto match,
        IReadOnlyList<DictionaryComponentState> states,
        IReadOnlyList<LexicalRelation> relations,
        Language learningLanguage,
        Language referenceLanguage,
        DictionaryResolutionQuery query,
        bool reverseQuery,
        IReadOnlyDictionary<Guid, string> definitionStatuses)
    {
        var lexeme = match.Lexeme;
        var senses = lexeme.Senses
            .Select(sense => sense with
            {
                ReferenceDefinitionStatus = sense.ReferenceDefinitionStatus is "ready" or "needs_review"
                    ? sense.ReferenceDefinitionStatus : definitionStatuses.GetValueOrDefault(sense.Id, sense.ReferenceDefinitionStatus),
                Translations = sense.Translations.Where(translation =>
                    translation.TargetLanguageCode == referenceLanguage.Code
                    && !string.IsNullOrWhiteSpace(translation.TranslationText)).Select(translation=>translation with
                    {ReferenceDefinitionStatus=translation.ReferenceDefinitionStatus is "ready" or "needs_review"
                        ? translation.ReferenceDefinitionStatus : definitionStatuses.GetValueOrDefault(sense.Id,translation.ReferenceDefinitionStatus)}).ToArray()
            })
            .Where(sense => sense.Translations.Count > 0).ToArray();
        var senseIds = senses.Select(sense => sense.Id).ToHashSet();
        var componentStates = states.Where(state => state.WordLexemeId == lexeme.Id
                && (!state.WordSenseId.HasValue || senseIds.Contains(state.WordSenseId.Value)))
            .OrderBy(state => state.ComponentType).ThenBy(state => state.WordSenseId)
            .Select(state => new DictionaryComponentStateDto(
                Snake(state.ComponentType), state.WordSenseId,
                state.ReferenceLanguageId.HasValue ? referenceLanguage.Code : null,
                Snake(state.CoverageStatus), Snake(state.ReviewStatus),
                !state.ReviewedRevision.HasValue || state.ReviewedRevision.Value < state.ContentRevision
                    || (state.NextReviewAtUtc.HasValue && state.NextReviewAtUtc.Value <= query.UtcNow)
                    || (learningLanguage.Code == "de" && lexeme.PartOfSpeechCode == "verb"
                        && state.CompletenessProfileVersion != (state.ComponentType == DictionaryComponentType.SenseDefinitions
                            ? (state.CompletenessProfileVersion=="translation-definition-v1" ? "translation-definition-v1" : "reference-definition-v1") : query.GermanVerbProfileVersion))))
            .ToArray();
        var lexicalRelations = relations.Where(relation => relation.SourceWordLexemeId == lexeme.Id
                && (!relation.SourceSenseId.HasValue || senseIds.Contains(relation.SourceSenseId.Value)))
            .Select(relation => new DictionaryLexicalRelationDto(relation.Id, relation.SourceSenseId,
                relation.RelationType, relation.TargetText, learningLanguage.Code,
                relation.TargetWordId, relation.TargetWordLexemeId, relation.TargetSenseId,
                Snake(relation.ResolutionStatus))).ToArray();

        return new(reverseQuery ? "reference_translation" : match.MatchType, match.MatchedText,
            reverseQuery ? [] : match.MatchedFormIds, match.Word,
            new(lexeme.Id, lexeme.PartOfSpeechId, lexeme.PartOfSpeechCode, lexeme.PartOfSpeechName,
                JsonNamingPolicy.SnakeCaseLower.ConvertName(lexeme.EntryKind), lexeme.LexemeKey, lexeme.DisplayOrder,
                senses, lexeme.Forms, lexeme.GrammarProfiles, lexeme.Pronunciations, lexeme.Examples,
                lexicalRelations, componentStates));
    }

    private static string Snake<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}
