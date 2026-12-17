using System.Data;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static bool ValidDetails(DictionaryDetailsRequest? r)
    {
        if(r is null||r.WordLexemeId==Guid.Empty||r.WordSenseId==Guid.Empty||r.ReferenceLanguage!="en")return false;
        if(r.Component=="sense_details")return r.WordSenseId.HasValue&&r.Selector is null;
        if(r.Component=="pronunciation")return r.WordSenseId is null&&r.Selector is null;
        if(r.Component!="grammar_morphology")return false;
        try{DictionaryLazyContract.ValidateSelector(r.Selector);}
        catch(DictionaryAiContractException){return false;}
        return (r.Selector!.Section=="sense_valency")==r.WordSenseId.HasValue;
    }

    private async Task<DictionaryDetailsResult> MapLazyDetailsAsync(
        LexiLoop.Infrastructure.Persistence.LexiLoopDbContext db,DictionaryDetailsRequest request,
        WordLexeme owner,string status,Guid? jobId,string? reason,CancellationToken token)
    {
        var matches=await QueryMatchesAsync(db,new(owner.Word.Text,"de","de","en"),token);
        var match=matches.SingleOrDefault(m=>m.Lexeme.Id==owner.Id);
        DictionaryAiGrammarProfile? grammar = null;
        if(match is not null)
        {
            var senses=request.WordSenseId.HasValue?match.Lexeme.Senses.Where(s=>s.Id==request.WordSenseId).ToArray():[];
            var forms=request.Component=="grammar_morphology"?match.Lexeme.Forms.Where(f=>request.Selector!.Section=="active_slot"
                ?f.Mood==request.Selector.Mood&&f.Tense==request.Selector.Tense&&f.GrammaticalPerson==request.Selector.Person&&f.GrammaticalNumber==request.Selector.Number
                :request.Selector.Section=="principal_parts"&&f.FormType is "infinitive" or "present_3sg" or "preterite" or "past_participle").ToArray():[];
            match=match with{Lexeme=match.Lexeme with{Senses=senses,Forms=forms,GrammarProfiles=[],
                Pronunciations=request.Component=="pronunciation"?match.Lexeme.Pronunciations.Where(p=>p.WordFormId is null).ToArray():[],
                LexicalRelations=request.Component=="sense_details"?match.Lexeme.LexicalRelations.Where(r=>r.WordSenseId==request.WordSenseId).ToArray():[],Examples=[],
                ComponentStates=match.Lexeme.ComponentStates.Where(s=>request.Component=="sense_details"
                    ?s.WordSenseId==request.WordSenseId&&(s.ComponentType=="sense_details"||s.ComponentType=="sense_definitions"||s.ComponentType=="lexical_relations")
                    :s.WordSenseId is null&&s.ComponentType==(request.Component=="pronunciation"?"pronunciations":"grammar_morphology")).ToArray()}};
            if(request.Component=="grammar_morphology")
            {
                var selected=owner.GrammarProfiles.Select(p=>SelectGrammar(ReadGrammar(p),request.Selector!,
                    request.WordSenseId.HasValue?Ref(request.WordSenseId.Value,"sense"):null)).ToArray();
                grammar=new(selected.SelectMany(p=>p.Classification).ToArray(),selected.SelectMany(p=>p.PrincipalParts).ToArray(),
                    selected.SelectMany(p=>p.ActiveParadigms).ToArray(),selected.SelectMany(p=>p.SenseValency).ToArray());
            }
        }
        return new(status,owner.Id,request.WordSenseId,request.Component,match,jobId,reason){GrammarSection=grammar};
    }

    public async Task<DictionaryDetailsResult> RequestDetailsAsync(DictionaryDetailsRequest request,CancellationToken token)
    {
        if(!ValidDetails(request))return new("invalid_input",request?.WordLexemeId??Guid.Empty,
            request?.WordSenseId,request?.Component??"",null,null,"invalid_input");
        try
        {
            await using var db=Open();
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,token);
            await LockAsync(db,token);
            var (learning,reference)=await LanguagesAsync(db,token);
            var owner=await GraphAsync(db,request.WordLexemeId,token);
            if(owner is null||owner.Word.LanguageId!=learning
                ||!await db.PartsOfSpeech.AnyAsync(p=>p.Id==owner.PartOfSpeechId&&p.Code=="verb",token)
                ||request.WordSenseId.HasValue&&!owner.Senses.Any(s=>s.Id==request.WordSenseId))
                return new("not_found",request.WordLexemeId,request.WordSenseId,request.Component,null,null,"unsupported_profile");
            var schema=request.Component switch{"sense_details"=>DictionaryLazyContract.DetailsV3Schema,
                "grammar_morphology"=>DictionaryLazyContract.GrammarSchema,_=>DictionaryAiPronunciationContract.SchemaVersion};
            var stage=request.Component=="sense_details"?DictionaryAiStage.LexicalRelations
                :request.Component=="grammar_morphology"?DictionaryAiStage.GrammarMorphology:DictionaryAiStage.Pronunciation;
            var key=request.Component=="sense_details"?"details":request.Selector?.RequestKey??"owner";
            var probe=new DictionaryQueryJob(Guid.NewGuid(),DictionaryQueryJobPurpose.Optional,stage,schema,null,null,
                owner.Id,clock.UtcNow,request.WordSenseId,key);
            if(owner.ComponentStates.Any(s=>s.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected
                &&(s.WordSenseId==request.WordSenseId||s.WordSenseId is null&&s.ComponentType==DictionaryComponentType.SenseInventory)
                &&(s.ComponentType!=DictionaryComponentType.SenseDefinitions||request.Component=="sense_details"&&s.ReferenceLanguageId==reference
                    && s.CompletenessProfileVersion==DictionaryLazyContract.TranslationDefinitionProfile))
                ||await CorrectionAdmissionAsync(db,owner.Id,reference,token) is not null)
                return await MapLazyDetailsAsync(db,request,owner,"needs_review",null,"pending_review",token);
            if(request.Component=="sense_details"&&owner.Senses.Single(s=>s.Id==request.WordSenseId).Translations
                .Any(t=>t.TargetLanguageId==reference && t.ReferenceDefinitionText is not null)
                &&owner.ComponentStates.Any(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions && s.WordSenseId==request.WordSenseId
                    && s.ReferenceLanguageId==reference && s.CompletenessProfileVersion==DictionaryLazyContract.TranslationDefinitionProfile)
                &&!TranslationDefinitionsReady(owner,request.WordSenseId!.Value,reference))
                return await MapLazyDetailsAsync(db,request,owner,"needs_review",null,"pending_review",token);
            if(LazyReady(owner,probe,reference))
                return await MapLazyDetailsAsync(db,request,owner,"ready",null,null,token);
            if(!Enabled||queryAllocation is not {IsActive:true}||queryGate?.Ready!=true)
                return await MapLazyDetailsAsync(db,request,owner,HasLazyData(owner,probe,reference)?"partial":"unavailable",null,"allocation_inactive",token);
            RequireQueryAllocation();
            var now=clock.UtcNow;
            var context=await QueryContextAsync(db,new(owner.Word.Text,"de","de","en"),token);
            var roots=await db.DictionaryQueryOperations.Where(r=>(r.NormalizedQueryText==owner.Word.Text
                ||db.DictionaryQueryCandidates.Any(c=>c.OperationId==r.Id&&c.WordLexemeId==owner.Id))
                &&r.LearningLanguageId==learning&&r.ReferenceLanguageId==reference
                &&r.AllocationId==queryAllocation!.AllocationId&&r.LimitsVersion==DictionaryQueryCapacity.LimitsVersion)
                .OrderByDescending(r=>r.CreatedAtUtc).ToArrayAsync(token);
            if(roots.Any(r=>r.LastFailureCode == "unknown_billing" && !AllowsUnsettledHistory || queryPolicy?.EnforceCostLimits != false
                && r.LastFailureCode is "chain_budget_limit" or "job_cost_limit" or "run_cost_limit"))
                return await MapLazyDetailsAsync(db,request,owner,"unavailable",null,"allocation_inactive",token);
            DictionaryQueryOperation? root=null;
            var partialCoreReview=false;
            foreach(var candidateRoot in roots.Where(r=>r.ExpiresAtUtc>now
                &&(r.OptionalDeadlineAtUtc is null||r.OptionalDeadlineAtUtc>now)))
            {
                if(!SameJson(candidateRoot.ContextJson,await QueryContextAsync(db,RootRequest(candidateRoot),token)))continue;
                var partial=candidateRoot.LastFailureCode=="pending_review"
                    &&await HasPartialCoreQualityAsync(db,candidateRoot.Id,token);
                if(candidateRoot.LastFailureCode is not null&&!partial)continue;
                if(request.Component=="sense_details"
                    &&owner.ComponentStates.Any(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
                        &&s.WordSenseId==request.WordSenseId&&s.ReferenceLanguageId==reference
                        &&s.CompletenessProfileVersion==DictionaryLazyContract.TranslationDefinitionProfile
                        &&s.CoverageStatus==DictionaryComponentCoverageStatus.Partial&&s.ReviewStatus==DictionaryComponentReviewStatus.Unreviewed)
                    &&await db.DictionaryQueryJobs.AnyAsync(j=>j.OperationId==candidateRoot.Id&&j.WordLexemeId==owner.Id
                        &&j.WordSenseId==request.WordSenseId&&j.SchemaVersion==DictionaryLazyContract.DetailsV3Schema
                        &&j.State==DictionaryQueryJobState.Completed&&j.ContextJson!=null
                        &&EF.Functions.JsonContains(j.ContextJson,"{\"definitionSetPolicy\":\"pending-definition-sets-v2\"}"),token))
                    continue;
                root=candidateRoot;partialCoreReview=partial;break;
            }
            if(root is null)
            {
                if(await db.DictionaryQueryOperations.CountAsync(token)>=100)
                    return await MapLazyDetailsAsync(db,request,owner,"unavailable",null,"retention_capacity",token);
                root=new(owner.Word.Text,learning,learning,reference,queryAllocation!.AllocationId,context,now,now);
                root.SkipDiscovery(now);db.DictionaryQueryOperations.Add(root);
                await PublishQueryMatchesAsync(db,root,await QueryMatchesAsync(db,RootRequest(root),token),token);
            }
            var existing=await db.DictionaryQueryJobs.FirstOrDefaultAsync(j=>j.OperationId==root.Id
                &&j.WordLexemeId==owner.Id&&j.WordSenseId==request.WordSenseId&&j.RequestKey==key&&j.Stage==stage
                &&j.Purpose==DictionaryQueryJobPurpose.Optional,token);
            if(existing is not null)
                return await MapLazyDetailsAsync(db,request,owner,
                    existing.State is DictionaryQueryJobState.Pending or DictionaryQueryJobState.InProgress or DictionaryQueryJobState.WaitingExternal
                        ?"pending":existing.LastFailureCode is "pending_review" or "correction_required"?"needs_review"
                        :existing.State==DictionaryQueryJobState.Completed?"partial":"unavailable",
                    existing.Id,existing.LastFailureCode,token);
            if(await db.DictionaryQueryJobs.CountAsync(j=>j.OperationId==root.Id,token)>=400
                ||await db.DictionaryQueryJobs.CountAsync(j=>j.State==DictionaryQueryJobState.Pending||j.State==DictionaryQueryJobState.WaitingExternal,token)>=100
                ||!await QueryStorageFitsAsync(db,context,token))
                return await MapLazyDetailsAsync(db,request,owner,"unavailable",null,"retention_capacity",token);
            root.RequestFocusedOptional(clock.UtcNow,partialCoreReview);
            var job=new DictionaryQueryJob(root.Id,DictionaryQueryJobPurpose.Optional,stage,schema,null,null,
                owner.Id,clock.UtcNow,request.WordSenseId,key);
            db.DictionaryQueryJobs.Add(job);await db.SaveChangesAsync(token);await tx.CommitAsync(token);
            return await MapLazyDetailsAsync(db,request,owner,"pending",job.Id,null,token);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(Exception e) when(e is DictionaryAiProviderException or DictionaryAiContractException
            or DbUpdateException || FindDatabaseException(e) is not null)
        {return new("unavailable",request.WordLexemeId,request.WordSenseId,request.Component,null,null,
            e is DictionaryAiProviderException p?SafeQueryFailure(p.ReasonCode):"persistence_unavailable");}
    }

    public async Task<DictionaryDetailsResult> ReadDetailsAsync(Guid requestId,CancellationToken token)
    {
        await using var db=Open();
        var job=await db.DictionaryQueryJobs.AsNoTracking().SingleOrDefaultAsync(j=>j.Id==requestId
            &&j.Purpose==DictionaryQueryJobPurpose.Optional,token);
        if(job?.WordLexemeId is null)return new("not_found",Guid.Empty,null,"",null,null,"invalid_input");
        var root=await db.DictionaryQueryOperations.AsNoTracking().SingleAsync(r=>r.Id==job.OperationId,token);
        if(root.LimitsVersion!=DictionaryQueryCapacity.LimitsVersion)return new("unavailable",job.WordLexemeId.Value,
            job.WordSenseId,"",null,requestId,"context_changed");
        var owner=await GraphAsync(db,job.WordLexemeId.Value,token);
        if(owner is null)return new("not_found",job.WordLexemeId.Value,job.WordSenseId,"",null,requestId,"context_changed");
        var key=job.RequestKey.Split(':');
        var selector=job.Stage==DictionaryAiStage.GrammarMorphology
            ?key[0]=="active_slot"?new DictionaryGrammarSelector(key[0],key[1],key[2],key[3],key[4]=="none"?null:key[4])
                :new DictionaryGrammarSelector(key[0]):null;
        var request=new DictionaryDetailsRequest(owner.Id,job.WordSenseId,"en",
            DictionaryLazyContract.IsSenseDetails(job.SchemaVersion)?"sense_details":KindText(job.Stage),selector);
        var status=job.State is DictionaryQueryJobState.Pending or DictionaryQueryJobState.InProgress or DictionaryQueryJobState.WaitingExternal
            ?"pending":job.LastFailureCode is "pending_review" or "correction_required"?"needs_review"
                :owner.ComponentStates.Any(s=>s.WordSenseId==job.WordSenseId&&s.ReviewStatus==DictionaryComponentReviewStatus.NeedsReview
                    &&(s.ComponentType!=DictionaryComponentType.SenseDefinitions||DictionaryLazyContract.IsSenseDetails(job.SchemaVersion)&&s.ReferenceLanguageId==root.ReferenceLanguageId))?"needs_review"
                :job.State==DictionaryQueryJobState.Completed?LazyReady(owner,job,root.ReferenceLanguageId)?"ready":"partial":"unavailable";
        return await MapLazyDetailsAsync(db,request,owner,status,job.Id,job.LastFailureCode,token);
    }

    public async Task<DictionaryQueryStartResult> ContinueCoreAsync(DictionaryCoreContinuationRequest request,CancellationToken token)
    {
        if(request.OperationId==Guid.Empty||request.PageNumber is <2 or >16||request.MembershipRevision<0)
            return new(QueryContract,"invalid_input",null,[],null,"cursor_invalid");
        RequireQueryAllocation();
        await using var db=Open();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,token);
        await LockAsync(db,token);
        var root=await OwnedQueryRootAsync(db,request.OperationId,token);
        var matches=await QueryMatchesAsync(db,RootRequest(root),token);
        var replay = await db.DictionaryQueryPages.AnyAsync(p=>p.OperationId==root.Id&&p.PageNumber==request.PageNumber,token);
        if(replay && root.LimitsVersion==DictionaryQueryCapacity.LimitsVersion && request.MembershipRevision<=root.ResultRevision)
            return new(QueryContract,"admitted",root.Id,matches,await QueryProgressAsync(db,root,matches.Count,null,token),null);
        if(root.LimitsVersion!=DictionaryQueryCapacity.LimitsVersion||root.NextPageNumber!=request.PageNumber
            ||root.ResultRevision!=request.MembershipRevision||root.LastFailureCode is not null
            ||!SameJson(root.ContextJson,await QueryContextAsync(db,RootRequest(root),token)))
            return new(QueryContract,"not_admitted",root.Id,matches,null,"context_changed");
        var existing=await db.DictionaryQueryPages.AnyAsync(p=>p.OperationId==root.Id&&p.PageNumber==request.PageNumber,token);
        if(!existing)
        {
            root.ContinueExplicitly(clock.UtcNow);await AddLazyPageAsync(db,root,request.PageNumber,token);
            await db.SaveChangesAsync(token);await tx.CommitAsync(token);
        }
        return new(QueryContract,"admitted",root.Id,matches,
            await QueryProgressAsync(db,root,matches.Count,null,token),null);
    }
}
