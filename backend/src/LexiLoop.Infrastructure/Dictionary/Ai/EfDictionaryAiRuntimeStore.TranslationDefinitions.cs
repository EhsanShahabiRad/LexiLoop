using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private IReadOnlyList<DictionaryTranslationDefinitionContext> TranslationDefinitionContext(WordLexeme owner,Guid reference) =>
        owner.Senses.SelectMany(s=>s.Translations.Where(t=>t.TargetLanguageId==reference && t.ReferenceDefinitionText is not null)
            .Select(t=>new DictionaryTranslationDefinitionContext(Ref(s.Id,"sense"),Ref(t.Id,"translation"),"en",t.ReferenceDefinitionText!))).ToArray();

    private bool TranslationDefinitionsReady(WordLexeme owner,Guid senseId,Guid reference)
    {
        var translations=owner.Senses.Single(s=>s.Id==senseId).Translations.Where(t=>t.TargetLanguageId==reference).ToArray();
        if(translations.Length==0 || translations.Any(t=>t.ReferenceDefinitionText is null)) return false;
        var state=owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
            && s.WordSenseId==senseId && s.ReferenceLanguageId==reference);
        return state is not null && state.CompletenessProfileVersion==DictionaryLazyContract.TranslationDefinitionProfile
            && state.CoverageStatus==DictionaryComponentCoverageStatus.Complete && state.ReviewedRevision==state.ContentRevision
            && state.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
            && (state.NextReviewAtUtc is null || state.NextReviewAtUtc>clock.UtcNow);
    }

    private async Task<bool> CommitTranslationDefinitionsAsync(LexiLoopDbContext db,WordLexeme owner,WordSense sense,Guid reference,
        DictionaryAiStageWork work,object result,string senseRef,Guid source,CancellationToken token)
    {
        if(TranslationDefinitionsReady(owner,sense.Id,reference)) return false;
        var translations=sense.Translations.Where(t=>t.TargetLanguageId==reference).ToArray();
        var incoming=DictionaryLazyContract.TranslationDefinitions(result).Where(d=>d.SenseRef==senseRef).ToArray();
        var state=await DefinitionStateAsync(db,owner,sense,reference,token);
        // Retained stale text is review evidence, never automatic freshness proof.
        if(translations.Any(t=>t.ReferenceDefinitionText is not null)
            && (state.CompletenessProfileVersion!=DictionaryLazyContract.TranslationDefinitionProfile
                || state.CoverageStatus!=DictionaryComponentCoverageStatus.Complete || state.ReviewedRevision!=state.ContentRevision
                || state.ReviewStatus is not (DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified)
                || state.NextReviewAtUtc<=clock.UtcNow)) return false;
        var publish=translations.Length>0 && translations.All(t=>t.ReferenceDefinitionText is not null || incoming.Any(d=>d.TranslationText==t.TranslationText
            && DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work,result,d)));
        var omissionOnly = DictionaryLazyContract.AllowsPendingDefinitionSets(work.Request)
            && translations.Any(t=>!incoming.Any(d=>d.TranslationText==t.TranslationText))
            && incoming.All(d=>DictionaryAiCoreQualityContract.TranslationDefinitionApproved(work,result,d));
        var changed=false;
        if(publish) foreach(var translation in translations.Where(t=>t.ReferenceDefinitionText is null))
        {
            var definition=incoming.Single(d=>d.TranslationText==translation.TranslationText);
            translation.CompleteMissingReferenceDefinition(definition.Definition.Text!,source,clock.UtcNow); changed=true;
        }
        await db.SaveChangesAsync(token); var now=clock.UtcNow;
        await db.DictionaryComponentStates.Where(s=>s.Id==state.Id).ExecuteUpdateAsync(set=>set
            .SetProperty(s=>s.ContentRevision,s=>s.ContentRevision+(changed?1:0))
            .SetProperty(s=>s.ReviewedRevision,s=>publish?(int?)(s.ContentRevision+(changed?1:0)):null)
            .SetProperty(s=>s.CoverageStatus,publish?DictionaryComponentCoverageStatus.Complete:DictionaryComponentCoverageStatus.Partial)
            .SetProperty(s=>s.ReviewStatus,publish?DictionaryComponentReviewStatus.AiReviewed
                :omissionOnly?DictionaryComponentReviewStatus.Unreviewed:DictionaryComponentReviewStatus.NeedsReview)
            .SetProperty(s=>s.CompletenessProfileVersion,DictionaryLazyContract.TranslationDefinitionProfile)
            .SetProperty(s=>s.LastReviewSourceId,!publish&&omissionOnly?(Guid?)null:source)
            .SetProperty(s=>s.LastReviewedAtUtc,!publish&&omissionOnly?(DateTime?)null:now)
            .SetProperty(s=>s.NextReviewAtUtc,publish?(DateTime?)now.AddMonths(6):null).SetProperty(s=>s.UpdatedAtUtc,now),token);
        await db.Entry(state).ReloadAsync(token); return changed;
    }
}
