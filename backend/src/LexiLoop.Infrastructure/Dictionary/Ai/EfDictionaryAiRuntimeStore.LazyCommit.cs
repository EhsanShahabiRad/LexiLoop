using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private async Task CommitLazyJobAsync(DictionaryAiStageWork work,object result,CancellationToken token)
    {
        if(!queryWorks.TryGetValue(work.Permit.WorkItemId,out var owned)||!ReferenceEquals(owned.Work,work))
            throw new DictionaryAiProviderException("work_not_owned");
        DictionaryAiRuntimeValidation.Validate(work,result);
        if (result is DictionaryVerbResolutionResult { Data: null } or DictionaryVerbCoreResult { Data: null }
            or DictionaryVerbCoreV2Result { Data: null })
            throw new DictionaryAiProviderException("no_supported_result");
        result=DictionaryAiCoreQualityContract.FreezeForPersistence(work,result);
        await using var db=Open();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,token);
        await LockAsync(db,token);
        var(root,job)=await ValidateLazyWorkAsync(db,owned,token);
        RequireRecordedCoreQuality(work,result,job);
        var source=await SourceAsync(db,work,token);
        await db.SaveChangesAsync(token);
        if(result is DictionaryVerbResolutionResult resolution)
            await CommitVerbResolutionAsync(db,root,job,work,resolution,source.Id,token);
        else if(result is DictionaryVerbCoreV2Result referenceCore)
            await CommitLazyCoreAsync(db,root,job,work,referenceCore.ToLegacy(),source.Id,token,referenceCore);
        else if(result is DictionaryVerbCoreResult core)
            await CommitLazyCoreAsync(db,root,job,work,core,source.Id,token);
        else
        {
            var owner=await GraphAsync(db,job.WordLexemeId!.Value,token)
                ??throw new DictionaryAiProviderException("context_changed");
            if(result is DictionarySenseDetailsV2Result referenceDetails)
            {
                await CommitSenseDetailsAsync(db,root,job,owner,referenceDetails.ToLegacy(),source.Id,token);
                var sense=owner.Senses.Single(s=>s.Id==job.WordSenseId);
                if(referenceDetails is DictionarySenseDetailsV3Result translated)
                    await CommitTranslationDefinitionsAsync(db,owner,sense,root.ReferenceLanguageId,work,result,
                        ((DictionarySenseDetailsV3Request)work.Request).ExistingData.Senses.Single().Reference,source.Id,token);
                else await CommitDefinitionAsync(db,owner,sense,root.ReferenceLanguageId,referenceDetails.Data!.ReferenceDefinition,
                    DictionaryAiCoreQualityContract.DefinitionApproved(work,result,((DictionarySenseDetailsV2Request)work.Request).ExistingData.Senses.Single().Reference),source.Id,token);
            }
            else if(result is DictionarySenseDetailsResult details)
                await CommitSenseDetailsAsync(db,root,job,owner,details,source.Id,token);
            else if(result is DictionaryVerbGrammarSectionResult grammar)
                await CommitGrammarSectionAsync(db,root,job,owner,grammar,source.Id,token);
            else if(result is DictionaryAiPronunciationResult pronunciation)
            {
                var added=AddPronunciations(db,owner,pronunciation,root.LearningLanguageId,source.Id);
                var states=await LazyStatesAsync(db,owner,job,root.ReferenceLanguageId,token);
                await UpdateLazyStateAsync(db,states[0],source.Id,added,true,false,token);
            }
            else throw new DictionaryAiProviderException("invalid_candidate");
        }
        if(DictionaryLazyContract.IsReferenceDefinition(work.Scope.SchemaVersion)) RecordDefinitionEvidence(job,work,result);
        job.Finish(clock.UtcNow);
        await db.SaveChangesAsync(token);
        await FinishQueryLeaseAsync(db,work,null,source.Id,token);
        var canonical=await QueryMatchesAsync(db,RootRequest(root),token);
        await PublishQueryMatchesAsync(db,root,canonical,token);
        var context=await QueryContextAsync(db,RootRequest(root),token);
        if(!await QueryStorageFitsAsync(db,context,token,root.ContextJson))
            throw new DictionaryAiProviderException("retention_capacity");
        root.AdvanceContext(context,clock.UtcNow);
        await CompleteQueryMilestonesAsync(db,root,token);
        await db.SaveChangesAsync(token);await tx.CommitAsync(token);
        bindings[work.Permit.WorkItemId].Committed=true;
        bindings[work.Permit.WorkItemId].Finished=true;
    }

    private async Task CommitLazyCoreAsync(LexiLoopDbContext db,DictionaryQueryOperation root,DictionaryQueryJob job,
        DictionaryAiStageWork work,DictionaryVerbCoreResult result,Guid source,CancellationToken token,
        DictionaryVerbCoreV2Result? referenceOriginal = null)
    {
        var page=await db.DictionaryQueryPages.SingleAsync(p=>p.Id==job.PageId&&p.OperationId==root.Id,token);
        var candidates=await db.DictionaryQueryCandidates.Where(c=>c.OperationId==root.Id).ToListAsync(token);
        var verifiedOwners = await HasResolutionPageAsync(db,root.Id,token);
        if(verifiedOwners && result.Data!.Candidates.Any(c => c.ExistingLexemeRef is null
            || !candidates.Any(old => old.WordLexemeId == Id(c.ExistingLexemeRef) && old.Lemma == c.Lemma
                && Kind(old.EntryKind) == c.EntryKind && old.VariantCode == c.VariantCode)))
            throw new DictionaryAiProviderException("invalid_references");
        var conditional = CorePageRequest(work.Request);
        var requestedOwners = conditional?.ExistingData.Select(o => Id(o.Reference)).ToHashSet() ?? [];
        if (verifiedOwners && result.Data!.Candidates.Any(c => c.MatchType != "headword" || c.MatchedForm is not null))
            throw new DictionaryAiProviderException("invalid_candidate");
        if (verifiedOwners && (conditional is null || result.Data!.Candidates.Any(c => !requestedOwners.Contains(Id(c.ExistingLexemeRef!)))) )
            throw new DictionaryAiProviderException("invalid_references");
        var initialScope = conditional is not null && !(await LemmaPagesAsync(db, root.Id, token)).Any(p => p.Lemma == conditional.QueryText);
        if (verifiedOwners && initialScope && conditional is not null
            && conditional.ExistingData.Any(o => !result.Data!.Candidates.Any(c => c.ExistingLexemeRef == o.Reference)))
            throw new DictionaryAiProviderException("no_supported_result");
        var original = result;
        if(referenceOriginal is not null)
        {
            if(DictionaryAiCoreQualityContract.Payload(referenceOriginal.ToLegacy())!=DictionaryAiCoreQualityContract.Payload(original))
                throw new DictionaryAiProviderException("context_changed");
            result=DictionaryAiCoreQualityContract.ApprovedReferenceCore(work,referenceOriginal).ToLegacy();
        }
        else result = DictionaryAiCoreQualityContract.ApprovedCompactCore(work, original);
        var partial = result.Data!.Candidates.Sum(c => c.Senses.Count) != original.Data!.Candidates.Sum(c => c.Senses.Count);
        var novel=0;var known=0;var progress=0;
        foreach(var item in result.Data!.Candidates)
        {
            var affectedSenses = new HashSet<Guid>();
            var newSense = false;
            var ownerChanged = false;
            WordLexeme owner;
            if(item.ExistingLexemeRef is not null)
            {
                owner=await GraphAsync(db,Id(item.ExistingLexemeRef),token)
                    ??throw new DictionaryAiProviderException("invalid_references");
                if(owner.Word.LanguageId!=root.LearningLanguageId||owner.Word.NormalizedText!=Word.Normalize(item.Lemma)
                    ||Kind(owner.EntryKind)!=item.EntryKind||!await db.PartsOfSpeech.AnyAsync(p=>p.Id==owner.PartOfSpeechId&&p.Code=="verb",token)
                    ||ReadIdentity(owner) is {} identity&&identity.VariantCode!=item.VariantCode)
                    throw new DictionaryAiProviderException("ambiguous_canonical_identity");
            }
            else
            {
                var identity=new DictionaryAiIdentityCandidate(item.Lemma,"verb",item.EntryKind,item.MatchType,
                    root.NormalizedQueryText,item.Reference,null,new(DictionaryAiLexicalIdentity.Profile,item.VariantCode));
                var mappings=await CommitIdentitiesAsync(db,new(DictionaryAiIdentityContract.Schema("query_resolution"),
                    "query_resolution","completed",new("word",[identity]),[],null),work,
                    root.LearningLanguageId,root.ReferenceLanguageId,source,token);
                await db.SaveChangesAsync(token);
                owner=await GraphAsync(db,mappings.Single().Owner,token)
                    ??throw new DictionaryAiProviderException("persistence_unavailable");
            }
            if(await CorrectionAdmissionAsync(db,owner.Id,root.ReferenceLanguageId,token) is not null)
                throw new DictionaryAiProviderException("pending_review");
            var candidate=candidates.SingleOrDefault(c=>c.WordLexemeId==owner.Id);
            if(candidate is null)
            {
                if(candidates.Count>=64)throw new DictionaryAiProviderException("candidate_limit");
                candidate=new(root.Id,page.Id,candidates.Count+1,item.Reference,item.Lemma,"verb",
                    owner.EntryKind,DictionaryAiLexicalIdentity.Profile,item.VariantCode,clock.UtcNow);
                candidates.Add(candidate);db.DictionaryQueryCandidates.Add(candidate);novel++;
            }
            else known++;
            if(item.MatchedForm is {} form&&!owner.Forms.Any(f=>f.NormalizedFormText==Word.Normalize(form.FormText)
                &&f.FormType==form.FormType&&f.Mood==form.Mood&&f.Tense==form.Tense
                &&f.GrammaticalPerson==form.Person&&f.GrammaticalNumber==form.Number))
            {
                db.WordForms.Add(owner.AddForm(form.FormType,form.FormText,form.Tense,form.Mood,form.Person,form.Number,sourceId:source));
                progress++;
            }
            foreach(var input in item.Senses)
            {
                WordSense? sense=input.ExistingSenseRef is null?null:owner.Senses.SingleOrDefault(s=>s.Id==Id(input.ExistingSenseRef));
                if(input.ExistingSenseRef is not null&&sense is null)throw new DictionaryAiProviderException("invalid_references");
                sense??=owner.Senses.SingleOrDefault(s=>s.NormalizedDefinitionText==Word.Normalize(input.DefinitionText)
                    &&s.UsageNote==input.UsageNote&&s.RegisterLabel==input.RegisterLabel&&s.DomainLabel==input.DomainLabel);
                if(sense is null)
                {
                    if(owner.Senses.Count>=64)throw new DictionaryAiProviderException("context_limit");
                    sense=owner.AddSense(root.LearningLanguageId,input.DefinitionText,input.UsageNote,input.RegisterLabel,
                        input.DomainLabel,displayOrder:owner.Senses.Select(s=>s.DisplayOrder).DefaultIfEmpty(-1).Max()+1,sourceId:source);
                    db.WordSenses.Add(sense);progress++;newSense=true;ownerChanged=true;affectedSenses.Add(sense.Id);
                }
                var additions=input.Translations.Select(t=>new DictionaryAiNewTranslation(Ref(sense.Id,"sense"),
                    t.TranslationText,"en",t.UsageNote,t.RegisterLabel,t.TargetLookup)).ToArray();
                var changed=await AddTranslationsAsync(db,owner,new(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion,
                    "translation_completion","completed",new([],additions),[],null),root.ReferenceLanguageId,source,token,true);
                if(changed){progress++;ownerChanged=true;affectedSenses.Add(sense.Id);}
                if(referenceOriginal is not null)
                {
                    var proposed=referenceOriginal.Data!.Candidates.Single(c=>c.Reference==item.Reference).Senses.Single(s=>s.Reference==input.Reference);
                    if(referenceOriginal is DictionaryVerbCoreV3Result translated)
                    {
                        if(await CommitTranslationDefinitionsAsync(db,owner,sense,root.ReferenceLanguageId,work,translated,input.Reference,source,token)) progress++;
                    }
                    else if(await CommitDefinitionAsync(db,owner,sense,root.ReferenceLanguageId,proposed.ReferenceDefinition,
                        DictionaryAiCoreQualityContract.DefinitionApproved(work,referenceOriginal,input.Reference),source,token)) progress++;
                }
            }
            await db.SaveChangesAsync(token);
            var inventory=await EnsureStatesAsync(db,owner,"sense_inventory",root.ReferenceLanguageId,token);
            var translationStates=await EnsureStatesAsync(db,owner,"translation_completion",root.ReferenceLanguageId,token);
            foreach(var state in inventory)
                if(ownerChanged) await UpdateLazyStateAsync(db,state,source,true,false,false,token);
            foreach(var state in translationStates)
                if(state.WordSenseId.HasValue&&affectedSenses.Contains(state.WordSenseId.Value))
                    await UpdateLazyStateAsync(db,state,source,true,false,false,token);
            if(affectedSenses.Count>0)
                await db.DictionaryComponentStates.Where(s=>s.WordLexemeId==owner.Id&&s.ComponentType==DictionaryComponentType.SenseDetails
                    &&s.WordSenseId.HasValue&&affectedSenses.Contains(s.WordSenseId.Value))
                    .ExecuteUpdateAsync(set=>set.SetProperty(s=>s.CoverageStatus,DictionaryComponentCoverageStatus.Partial)
                        .SetProperty(s=>s.ContentRevision,s=>s.ContentRevision+1)
                        .SetProperty(s=>s.ReviewedRevision,(int?)null).SetProperty(s=>s.NextReviewAtUtc,(DateTime?)null),token);
            if(newSense)
                await db.DictionaryComponentStates.Where(s=>s.WordLexemeId==owner.Id&&s.WordSenseId==null
                    &&(s.ComponentType==DictionaryComponentType.GrammarMorphology||s.ComponentType==DictionaryComponentType.LexicalRelations))
                    .ExecuteUpdateAsync(set=>set.SetProperty(s=>s.CoverageStatus,DictionaryComponentCoverageStatus.Partial)
                        .SetProperty(s=>s.ContentRevision,s=>s.ContentRevision+1).SetProperty(s=>s.ReviewedRevision,(int?)null)
                        .SetProperty(s=>s.NextReviewAtUtc,(DateTime?)null),token);
            candidate.Bind(owner.Id,clock.UtcNow);candidate.MarkUsable(clock.UtcNow);
        }
        if(result.Data.Candidates.Count>0&&progress==0)throw new DictionaryAiProviderException("non_advancing_page");
        await db.SaveChangesAsync(token);
        var matches=await QueryMatchesAsync(db,RootRequest(root),token);
        if(result.Data.Candidates.Count>0&&result.Data.Candidates.Any(item=>!matches.Any(m=>m.Word.Text==item.Lemma)))
            throw new DictionaryAiProviderException("not_query_bound");
        if (verifiedOwners && (result.Data.Continuation == "exhausted" || partial))
            foreach (var unfinished in candidates.Where(c => c.WordLexemeId.HasValue && requestedOwners.Contains(c.WordLexemeId.Value)
                && c.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working))
            {
                unfinished.Fail(partial ? "pending_review" : "no_supported_result",partial,clock.UtcNow);
                root.RecordFailure(partial ? "pending_review" : "no_supported_result",clock.UtcNow);
            }
        page.Commit(result.Data.Continuation=="exhausted",novel,known,source,clock.UtcNow);
        await db.SaveChangesAsync(token);
        var pendingOwners = verifiedOwners && candidates.Any(c => c.State is DictionaryQueryCandidateState.Pending or DictionaryQueryCandidateState.Working);
        var exhausted = result.Data.Continuation == "exhausted" && !pendingOwners;
        if (verifiedOwners) exhausted = !pendingOwners && !(await LemmaPagesAsync(db, root.Id, token)).Any(p => p.Continuation == "more");
        root.AcceptPage(page.PageNumber,exhausted,candidates.Count,clock.UtcNow);
        if (pendingOwners) await AddLazyPageAsync(db,root,root.NextPageNumber,token);
        if (partial) root.RecordFailure("pending_review", clock.UtcNow);
    }

    private Task UpdateLazyStateAsync(LexiLoopDbContext db,DictionaryComponentState state,Guid source,
        bool changed,bool complete,bool review,CancellationToken token)
    {
        var increment=changed?1:0;var now=clock.UtcNow;
        return db.DictionaryComponentStates.Where(s=>s.Id==state.Id).ExecuteUpdateAsync(set=>set
            .SetProperty(s=>s.ContentRevision,s=>s.ContentRevision+increment)
            .SetProperty(s=>s.ReviewedRevision,s=>s.ContentRevision+increment)
            .SetProperty(s=>s.CoverageStatus,complete?DictionaryComponentCoverageStatus.Complete:DictionaryComponentCoverageStatus.Partial)
            .SetProperty(s=>s.ReviewStatus,review?DictionaryComponentReviewStatus.NeedsReview:DictionaryComponentReviewStatus.AiReviewed)
            .SetProperty(s=>s.CompletenessProfileVersion,"de-verb-v1").SetProperty(s=>s.LastReviewSourceId,source)
            .SetProperty(s=>s.LastReviewedAtUtc,now).SetProperty(s=>s.NextReviewAtUtc,complete?(DateTime?)now.AddMonths(6):null)
            .SetProperty(s=>s.UpdatedAtUtc,now),token);
    }

    private async Task CommitSenseDetailsAsync(LexiLoopDbContext db,DictionaryQueryOperation root,DictionaryQueryJob job,
        WordLexeme owner,DictionarySenseDetailsResult result,Guid source,CancellationToken token)
    {
        var sense=owner.Senses.Single(s=>s.Id==job.WordSenseId);
        var data=result.Data!;
        var changed=false;
        if(sense.UsageNote is null&&data.UsageNote is not null)
        {
            sense.CompleteMissingUsage(data.UsageNote,UsageProvenance(sense.FeaturesJson,source,sense.SourceId),source,clock.UtcNow);
            changed=true;
        }
        foreach(var note in data.TranslationNotes)
        {
            var translation=sense.Translations.Single(t=>t.Id==Id(note.TranslationRef)&&t.TargetLanguageId==root.ReferenceLanguageId);
            if(translation.UsageNote is null&&note.UsageNote is not null)
            {
                translation.CompleteMissingUsage(note.UsageNote,UsageProvenance(translation.FeaturesJson,source,translation.SourceId),source,clock.UtcNow);
                changed=true;
            }
        }
        changed|=AddRelations(db,owner,new(DictionaryAiLexicalRelationsContract.SchemaVersion,"lexical_relations",
            "completed",new(data.Relations),[],null),root.LearningLanguageId,source);
        await db.SaveChangesAsync(token);
        var states=await LazyStatesAsync(db,owner,job,root.ReferenceLanguageId,token);
        var complete=data.UsageAssessment=="assessed"&&data.TranslationNotes.All(n=>n.AssessmentStatus=="assessed")
            &&data.Relations.All(a=>a.AssessmentStatus=="assessed");
        await UpdateLazyStateAsync(db,states[0],source,changed,complete,!complete,token);
        var relation=owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.LexicalRelations&&s.WordSenseId==sense.Id);
        if(relation is null){relation=owner.AddComponentState(DictionaryComponentType.LexicalRelations,
            DictionaryComponentCoverageStatus.Missing,DictionaryComponentReviewStatus.Unreviewed,"de-verb-v1",sense);
            db.DictionaryComponentStates.Add(relation);await db.SaveChangesAsync(token);}
        await UpdateLazyStateAsync(db,relation,source,changed,data.Relations.All(a=>a.AssessmentStatus=="assessed"),
            data.Relations.Any(a=>a.AssessmentStatus=="uncertain"),token);
    }

    private static string UsageProvenance(string? features,Guid source,Guid? previousSource)
    {
        var value=features is null?new JsonObject():JsonNode.Parse(features) as JsonObject
            ??throw new DictionaryAiProviderException("context_changed");
        if(value["lexiloopUsageContributions"] is not null and not JsonArray)
            throw new DictionaryAiProviderException("context_changed");
        var list=value["lexiloopUsageContributions"] as JsonArray;
        if(list is null){list=new JsonArray();value["lexiloopUsageContributions"]=list;}
        if(list.Count>=64)throw new DictionaryAiProviderException("context_limit");
        list.Add(new JsonObject{["sourceId"]=source.ToString(),["previousSourceId"]=previousSource?.ToString(),["field"]="usage_note"});
        value["lexiloopUsageContributions"]=list;
        return value.ToJsonString(Json);
    }

    private async Task CommitGrammarSectionAsync(LexiLoopDbContext db,DictionaryQueryOperation root,DictionaryQueryJob job,
        WordLexeme owner,DictionaryVerbGrammarSectionResult result,Guid source,CancellationToken token)
    {
        // The shared typed merger only appends additions. Existing owned keys cannot be replaced implicitly.
        var request=(DictionaryVerbGrammarSectionRequest)BuildLazyDetails(owner,job,root.ReferenceLanguageId);
        var existing=request.ExistingData.GrammarProfiles.Select(p=>p.Data).ToArray();
        var data=result.Data!;
        if(data.Additions.Classification.Any(n=>existing.SelectMany(p=>p.Classification).Any(o=>o.Key==n.Key&&o.AssessmentStatus!="unknown"))
            ||data.Additions.PrincipalParts.Any(n=>existing.SelectMany(p=>p.PrincipalParts).Any(o=>o.Key==n.Key&&o.AssessmentStatus!="unknown"))
            ||data.Additions.ActiveParadigms.Any(n=>existing.SelectMany(p=>p.ActiveParadigms).Any(o=>o.Mood==n.Mood&&o.Tense==n.Tense&&o.Person==n.Person&&o.Number==n.Number&&o.AssessmentStatus!="unknown"))
            ||data.Additions.SenseValency.Any(n=>existing.SelectMany(p=>p.SenseValency).Any(o=>o.SenseRef==n.SenseRef&&o.AssessmentStatus!="unknown")))
            throw new DictionaryAiProviderException("correction_required");
        var changed=await AddGrammarAsync(db,owner,new(DictionaryAiGrammarContract.SchemaVersion,"grammar_morphology",
            "completed",data,[],null),source,token,true);
        await db.SaveChangesAsync(token);
        var states=await LazyStatesAsync(db,owner,job,root.ReferenceLanguageId,token);
        await UpdateLazyStateAsync(db,states[0],source,changed,false,false,token);
    }
}
