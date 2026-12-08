using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private async Task<DictionaryAiStageWork?> AcquireLazyQueryJobAsync(CancellationToken token)
    {
        RequireQueryAllocation();
        if(queryGate is null||queryLimiter is null)return null;
        await using var db=Open();
        if(!await queryGate.InitializeAsync(db,queryAllocation!,queryLimiter,token))return null;
        var escrow=queryLimiter.ReserveJob();
        if(escrow is null)return null;
        var transferred=false;
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,token);
            await LockAsync(db,token);
            var now=clock.UtcNow;
            var root=await db.DictionaryQueryOperations.Where(r=>r.AllocationId==queryAllocation!.AllocationId
                &&r.LimitsVersion==DictionaryQueryCapacity.LimitsVersion
                &&(r.ExecutionState==DictionaryQueryExecutionState.Queued||r.ExecutionState==DictionaryQueryExecutionState.Running))
                .OrderBy(r=>r.CreatedAtUtc).FirstOrDefaultAsync(token);
            if(root is null)return null;
            if(now>=root.ExpiresAtUtc){await StopQueryAsync(db,root,"deadline_exceeded",token);await db.SaveChangesAsync(token);await tx.CommitAsync(token);return null;}
            if(!SameJson(root.ContextJson,await QueryContextAsync(db,RootRequest(root),token)))
            {await StopQueryAsync(db,root,"context_changed",token);await db.SaveChangesAsync(token);await tx.CommitAsync(token);return null;}
            var jobs=await db.DictionaryQueryJobs.Where(j=>j.OperationId==root.Id
                &&(j.State==DictionaryQueryJobState.Pending||j.State==DictionaryQueryJobState.WaitingExternal)
                &&j.NotBeforeUtc<=now).OrderBy(j=>j.CreatedAtUtc).ThenBy(j=>j.Id).ToArrayAsync(token);
            foreach(var job in jobs)
            {
                if(!DictionaryLazyContract.IsLazy(job.SchemaVersion)
                    &&job.SchemaVersion!=DictionaryAiPronunciationContract.SchemaVersion)
                {job.Finish(now,"invalid_candidate");root.RecordFailure("invalid_candidate",now);continue;}
                if(!escrow.ResizeBeforeDispatch(DictionaryLazyContract.IsCorePage(job.SchemaVersion) || job.SchemaVersion==DictionaryLazyContract.ResolutionSchema || DictionaryLazyContract.IsSenseDetails(job.SchemaVersion)?4:3))continue;
                WordLexeme? owner=job.WordLexemeId.HasValue?await GraphAsync(db,job.WordLexemeId.Value,token):null;
                if(job.WordLexemeId.HasValue&&(owner is null||owner.Word.LanguageId!=root.LearningLanguageId
                    ||!await db.PartsOfSpeech.AnyAsync(p=>p.Id==owner.PartOfSpeechId&&p.Code=="verb",token)))
                {job.Finish(now,"context_changed");continue;}
                if(owner is not null&&await CorrectionAdmissionAsync(db,owner.Id,root.ReferenceLanguageId,token) is not null)
                {job.Finish(now,"pending_review");continue;}
                DictionaryComponentState[] states=[];
                if(owner is not null)
                {
                    states=await LazyStatesAsync(db,owner,job,root.ReferenceLanguageId,token);
                    if(states.Any(s=>(s.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected)
                        && !(job.SchemaVersion==DictionaryLazyContract.DetailsV3Schema && s.ComponentType==DictionaryComponentType.SenseDefinitions
                            && s.CompletenessProfileVersion!=DictionaryLazyContract.TranslationDefinitionProfile)))
                    {job.Finish(now,"pending_review");continue;}
                    if(LazyReady(owner,job,root.ReferenceLanguageId))
                    {job.Finish(now);continue;}
                }
                var prefix=owner is null?$"ai:lazy:page:{root.Id:N}:{job.PageId:N}:"
                    :$"ai:lazy:{owner.Id:N}:{job.WordSenseId?.ToString("N")??"owner"}:{root.ReferenceLanguageId:N}:{job.RequestKey}:{root.ProfileVersion}:";
                if(await db.DictionaryAiWorkItems.AnyAsync(w=>w.OperationKey.StartsWith(prefix)
                    &&(w.Status==DictionaryAiWorkStatus.Pending
                        ||w.Status==DictionaryAiWorkStatus.InProgress&&w.LeaseExpiresAtUtc>now),token))
                {job.WaitForExternal();job.Defer(now.AddMilliseconds(200));continue;}
                references.Clear();
                object body;
                try
                {
                    if(owner is null)
                    {
                        var page=await db.DictionaryQueryPages.SingleAsync(p=>p.Id==job.PageId&&p.OperationId==root.Id,token);
                        if(page.PageKind != (job.SchemaVersion==DictionaryLazyContract.ResolutionSchema ? "discovery" : "verb_core"))
                            throw new DictionaryAiProviderException("context_changed");
                        body=await BuildLazyPageAsync(db,root,job,page,token);
                        if(page.State==DictionaryQueryPageState.Pending)page.Start();
                        root.BeginDiscovery(now);
                    }
                    else
                    {
                        body=BuildLazyDetails(owner,job,root.ReferenceLanguageId);
                        if(DictionaryLazyContract.IsLazy(job.SchemaVersion))DictionaryLazyContract.ValidateRequest(body);
                    }
                }
                catch(Exception e) when(e is DictionaryAiContractException or DictionaryAiProviderException)
                {
                    var reason=e is DictionaryAiProviderException p?SafeQueryFailure(p.ReasonCode):"context_limit";
                    job.Finish(now,reason);
                    if(job.Purpose==DictionaryQueryJobPurpose.Discovery)
                    {
                        root.RecordFailure(reason,now);root.StopDiscovery(DictionaryQueryDiscoveryState.Failed,reason,now);
                        var page=await db.DictionaryQueryPages.SingleAsync(p=>p.Id==job.PageId,token);page.Fail(reason);
                        foreach(var pending in await db.DictionaryQueryCandidates.Where(c=>c.OperationId==root.Id
                            &&(c.State==DictionaryQueryCandidateState.Pending||c.State==DictionaryQueryCandidateState.Working)).ToArrayAsync(token))
                            pending.Fail(reason,reason=="pending_review",now);
                    }
                    continue;
                }
                var key=prefix+(states.Length==0?0:states[0].ContentRevision);
                var item=CreateQueryWorkItem(root,job,states,key,owner is not null);
                db.DictionaryAiWorkItems.Add(item);await db.SaveChangesAsync(token);
                var lease=Guid.NewGuid();
                var coreRequest = CorePageRequest(body);
                var scope=new DictionaryAiWorkScope(KindText(job.Stage),job.SchemaVersion,root.ProfileVersion,
                    owner?.Word.Text??coreRequest?.QueryText??root.NormalizedQueryText,
                    owner is null?coreRequest?.QueryLanguage??RootRequest(root).QueryLanguage:"de",
                    "de","en",owner is null?null:Ref(owner.Id,"lexeme"))
                    {FocusKey=job.RequestKey+":"+job.WordSenseId};
                var context=await LazyJobContextAsync(db,root,job,owner,body,token);
                if(!await QueryStorageFitsAsync(db,context,token))throw new DictionaryAiProviderException("retention_capacity");
                job.Acquire(item.Id,context,now,root.ExpiresAtUtc,root.OptionalDeadlineAtUtc);root.Start(now);
                await db.DictionaryAiWorkItems.Where(w=>w.Id==item.Id).ExecuteUpdateAsync(set=>set
                    .SetProperty(w=>w.Status,DictionaryAiWorkStatus.InProgress)
                    .SetProperty(w=>w.LeaseToken,lease).SetProperty(w=>w.LeaseExpiresAtUtc,now.AddSeconds(120))
                    .SetProperty(w=>w.StartedAtUtc,now).SetProperty(w=>w.UpdatedAtUtc,now),token);
                var work=new DictionaryAiStageWork(scope,new(item.Id,lease,now.AddSeconds(120),job.DeadlineAtUtc!.Value),body,owner?.Id);
                var binding=new Binding(work,owner is null?"":Stamp(owner),
                    owner?.ComponentStates.ToDictionary(s=>s.Id,s=>(s.ContentRevision,s.ReviewStatus,s.CoverageStatus,
                        s.CompletenessProfileVersion,s.ReviewedRevision))??[],states.Select(s=>s.Id).ToArray())
                { CorrectionBaseSnapshot=owner is null?null:await CorrectionBaseAsync(db,work,root.ReferenceLanguageId,token) };
                bindings.Add(item.Id,binding);queryWorks.Add(item.Id,new(root.Id,job.Id,work,escrow));
                await db.SaveChangesAsync(token);await tx.CommitAsync(token);
                transferred=true;return work;
            }
            await db.SaveChangesAsync(token);
            await CompleteQueryMilestonesAsync(db,root,token);await db.SaveChangesAsync(token);await tx.CommitAsync(token);
            return null;
        }
        finally{if(!transferred)escrow.Dispose();}
    }

    private bool HasLazyData(WordLexeme owner,DictionaryQueryJob job,Guid reference)
    {
        if(DictionaryLazyContract.IsSenseDetails(job.SchemaVersion))
        {
            var sense=owner.Senses.Single(s=>s.Id==job.WordSenseId);
            return sense.UsageNote is not null||sense.Translations.Any(t=>t.TargetLanguageId==reference&&t.UsageNote is not null)
                ||owner.LexicalRelations.Any(r=>r.SourceSenseId==sense.Id)||owner.ExampleSentences.Any(e=>e.SenseId==sense.Id);
        }
        if(job.Stage==DictionaryAiStage.Pronunciation)return owner.Pronunciations.Any(p=>p.WordFormId is null);
        var r=(DictionaryVerbGrammarSectionRequest)BuildLazyDetails(owner,job,reference);
        return r.ExistingData.Forms.Count>0||r.ExistingData.GrammarProfiles.Any(p=>p.Data.Classification.Count
            +p.Data.PrincipalParts.Count+p.Data.ActiveParadigms.Count+p.Data.SenseValency.Count>0);
    }

    private bool SenseDetailsReady(WordLexeme owner,Guid senseId,Guid reference) =>
        owner.ComponentStates.Any(s=>s.ComponentType==DictionaryComponentType.SenseDetails
                &&s.WordSenseId==senseId&&s.ReferenceLanguageId==reference
                &&s.CoverageStatus==DictionaryComponentCoverageStatus.Complete
                &&s.ReviewedRevision==s.ContentRevision&&s.CompletenessProfileVersion=="de-verb-v1"
                &&s.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
                &&(s.NextReviewAtUtc is null||s.NextReviewAtUtc>clock.UtcNow));

    private bool LazyReady(WordLexeme owner,DictionaryQueryJob job,Guid reference)
    {
        if(job.SchemaVersion==DictionaryLazyContract.DetailsV3Schema && !TranslationDefinitionsReady(owner,job.WordSenseId!.Value,reference)) return false;
        if(job.SchemaVersion==DictionaryLazyContract.DetailsV2Schema && !DefinitionReady(owner,job.WordSenseId!.Value,reference)) return false;
        if(DictionaryLazyContract.IsSenseDetails(job.SchemaVersion))
            return SenseDetailsReady(owner,job.WordSenseId!.Value,reference);
        if(job.Stage==DictionaryAiStage.Pronunciation)
            return owner.Pronunciations.Any(p=>p.WordFormId is null&&!string.IsNullOrWhiteSpace(p.Ipa));
        var request=(DictionaryVerbGrammarSectionRequest)BuildLazyDetails(owner,job,reference);
        var profiles=request.ExistingData.GrammarProfiles.Select(p=>p.Data).ToArray();
        return job.RequestKey switch
        {
            "classification"=>new[]{"conjugation_class","separability","reflexivity","auxiliary_selection","verb_kind"}
                .All(k=>profiles.SelectMany(p=>p.Classification).Any(f=>f.Key==k&&f.AssessmentStatus!="unknown")),
            "principal_parts"=>new[]{"infinitive","present_3sg","preterite","past_participle","auxiliary"}
                .All(k=>profiles.SelectMany(p=>p.PrincipalParts).Any(f=>f.Key==k&&f.AssessmentStatus!="unknown")),
            "sense_valency"=>profiles.SelectMany(p=>p.SenseValency).Any(v=>v.AssessmentStatus!="unknown"),
            _=>profiles.SelectMany(p=>p.ActiveParadigms).Any(v=>v.AssessmentStatus!="unknown")
        };
    }
}
