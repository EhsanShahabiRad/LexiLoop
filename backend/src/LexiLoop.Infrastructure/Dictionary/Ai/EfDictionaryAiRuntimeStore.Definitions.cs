using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static int DefinitionRevision(WordLexeme owner,Guid senseId,Guid reference) =>
        owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
            &&s.WordSenseId==senseId&&s.ReferenceLanguageId==reference)?.ContentRevision ?? 1;

    private bool DefinitionReady(WordLexeme owner,Guid senseId,Guid reference)
    {
        if(!owner.Senses.Single(s=>s.Id==senseId).Definitions.Any(d=>d.LanguageId==reference)) return false;
        var state=owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
            &&s.WordSenseId==senseId&&s.ReferenceLanguageId==reference);
        return state is null || state.CoverageStatus==DictionaryComponentCoverageStatus.Complete
            &&state.ReviewedRevision==state.ContentRevision&&state.CompletenessProfileVersion==DictionaryLazyContract.DefinitionProfile
            &&state.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
            &&(state.NextReviewAtUtc is null||state.NextReviewAtUtc>clock.UtcNow);
    }

    private static async Task<DictionaryComponentState> DefinitionStateAsync(LexiLoopDbContext db,WordLexeme owner,
        WordSense sense,Guid reference,CancellationToken token)
    {
        var state=owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
            &&s.WordSenseId==sense.Id&&s.ReferenceLanguageId==reference);
        if(state is null)
        {
            state=owner.AddComponentState(DictionaryComponentType.SenseDefinitions,DictionaryComponentCoverageStatus.Missing,
                DictionaryComponentReviewStatus.Unreviewed,DictionaryLazyContract.DefinitionProfile,sense,reference);
            db.DictionaryComponentStates.Add(state);
            await db.SaveChangesAsync(token);
        }
        return state;
    }

    private async Task<bool> CommitDefinitionAsync(LexiLoopDbContext db,WordLexeme owner,WordSense sense,Guid reference,
        DictionaryReferenceDefinitionAssessment assessment,bool approved,Guid source,CancellationToken token)
    {
        // Existing accepted data is immutable in this additive path, including when a later assessment is held.
        if(sense.Definitions.Any(d=>d.LanguageId==reference)) return false;
        var state=await DefinitionStateAsync(db,owner,sense,reference,token);
        var publish=approved&&assessment.AssessmentStatus=="assessed";
        if(publish) db.WordSenseDefinitions.Add(sense.AddDefinition(reference,assessment.Text!,source));
        var now=clock.UtcNow;
        await db.SaveChangesAsync(token);
        await db.DictionaryComponentStates.Where(s=>s.Id==state.Id).ExecuteUpdateAsync(set=>set
            .SetProperty(s=>s.ContentRevision,s=>s.ContentRevision+(publish?1:0))
            .SetProperty(s=>s.ReviewedRevision,s=>publish?(int?)(s.ContentRevision+1):null)
            .SetProperty(s=>s.CoverageStatus,publish?DictionaryComponentCoverageStatus.Complete:DictionaryComponentCoverageStatus.Partial)
            .SetProperty(s=>s.ReviewStatus,publish?DictionaryComponentReviewStatus.AiReviewed:DictionaryComponentReviewStatus.NeedsReview)
            .SetProperty(s=>s.CompletenessProfileVersion,DictionaryLazyContract.DefinitionProfile)
            .SetProperty(s=>s.LastReviewSourceId,source).SetProperty(s=>s.LastReviewedAtUtc,now)
            .SetProperty(s=>s.NextReviewAtUtc,publish?(DateTime?)now.AddMonths(6):null)
            .SetProperty(s=>s.UpdatedAtUtc,now),token);
        await db.Entry(state).ReloadAsync(token);
        return publish;
    }

    private static void RecordDefinitionEvidence(DictionaryQueryJob job,DictionaryAiStageWork work,object result)
    {
        var value=JsonNode.Parse(job.ContextJson!)!.AsObject();
        value["referenceDefinitionEvidence"]=JsonSerializer.SerializeToNode(new
        {schemaVersion="lexiloop-reference-definition-evidence-v1",parentSchemaVersion=work.Scope.SchemaVersion,
            workItemId=work.Permit.WorkItemId,candidate=result},Json);
        var text=value.ToJsonString(Json);
        BoundedJson(text,262144);
        job.RecordDefinitionEvidence(text);
    }
}
