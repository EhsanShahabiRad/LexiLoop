using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryDetailsService
{
    private static string LazyVariant(WordLexeme owner) => ReadIdentity(owner)?.VariantCode ?? "unspecified";

    private async Task<DictionaryQueryPage> AddLazyPageAsync(LexiLoopDbContext db, DictionaryQueryOperation root, int number, CancellationToken token, bool knownOwners = false)
    {
        if (root.LimitsVersion != DictionaryQueryCapacity.LimitsVersion || number is < 1 or > 16)
            throw new DictionaryAiProviderException("context_changed");
        var resolve = number == 1 && root.QueryLanguageId == root.LearningLanguageId && !knownOwners;
        var page = new DictionaryQueryPage(root.Id, number, clock.UtcNow, resolve ? "discovery" : "verb_core");
        db.DictionaryQueryPages.Add(page);
        db.DictionaryQueryJobs.Add(new(root.Id, DictionaryQueryJobPurpose.Discovery, DictionaryAiStage.QueryResolution,
            resolve ? DictionaryLazyContract.ResolutionSchema : DictionaryLazyContract.CoreV3Schema, page.Id, null, null, clock.UtcNow));
        await Task.CompletedTask;
        return page;
    }

    private DictionaryAiSenseContext LazySense(WordSense sense, Guid reference)
    {
        var translations = sense.Translations.Where(t => t.TargetLanguageId == reference).OrderBy(t => t.DisplayOrder)
            .Select(t => new DictionaryAiTranslationContext(Ref(t.Id,"translation"),t.TranslationText,"en",t.UsageNote,t.RegisterLabel)).ToArray();
        return new(Ref(sense.Id,"sense"),sense.DefinitionText,
            sense.DefinitionLanguageId == sense.WordLexeme.Word.LanguageId ? "de" : sense.DefinitionLanguageId == reference ? "en" : null,sense.UsageNote,sense.RegisterLabel,sense.DomainLabel,translations);
    }

    private Task<object> BuildLazyPageAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryJob job, DictionaryQueryPage page, CancellationToken token) =>
        job.SchemaVersion == DictionaryLazyContract.ResolutionSchema && page.PageKind == "discovery"
            ? Task.FromResult<object>(new DictionaryVerbOwnerResolutionRequest(root.NormalizedQueryText,"de","de","en","de-verb-v1"))
            : BuildCorePageAsync(db,root,job,page,token);

    private async Task<object> BuildCorePageAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryJob job, DictionaryQueryPage page, CancellationToken token)
    {
        var request=await BuildLazyCoreAsync(db,root,page,token);
        if(job.SchemaVersion==DictionaryLazyContract.CoreSchema) return request;
        if(job.SchemaVersion is not (DictionaryLazyContract.CoreV2Schema or DictionaryLazyContract.CoreV3Schema)) throw new DictionaryAiProviderException("context_changed");
        var definitions=new List<DictionaryReferenceDefinitionContext>();
        foreach(var context in request.ExistingData)
        {
            var owner=await GraphAsync(db,Id(context.Reference),token) ?? throw new DictionaryAiProviderException("context_changed");
            definitions.AddRange(owner.Senses.SelectMany(s=>s.Definitions.Where(d=>d.LanguageId==root.ReferenceLanguageId)
                .Select(d=>new DictionaryReferenceDefinitionContext(Ref(s.Id,"sense"),"en",d.DefinitionText,DefinitionRevision(owner,s.Id,root.ReferenceLanguageId)))));
        }
        if(job.SchemaVersion==DictionaryLazyContract.CoreV3Schema)
        {
            var translated=new List<DictionaryTranslationDefinitionContext>();
            foreach(var context in request.ExistingData)
            {
                var owner=await GraphAsync(db,Id(context.Reference),token) ?? throw new DictionaryAiProviderException("context_changed");
                translated.AddRange(TranslationDefinitionContext(owner,root.ReferenceLanguageId));
            }
            return new DictionaryVerbCoreV3Request(request.QueryText,request.QueryLanguage,"de","en","de-verb-v1",request.PageReference,request.PageNumber,request.ExistingData,translated)
                { DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy };
        }
        return new DictionaryVerbCoreV2Request(request.QueryText,request.QueryLanguage,"de","en","de-verb-v1",
            request.PageReference,request.PageNumber,request.ExistingData,definitions);
    }

    private async Task<DictionaryVerbCoreRequest> BuildLazyCoreAsync(
        LexiLoopDbContext db, DictionaryQueryOperation root, DictionaryQueryPage page, CancellationToken token)
    {
        var candidates = await DiscoverIdentityCoreAsync(db, RootRequest(root), token);
        var resolved = await HasResolutionPageAsync(db,root.Id,token);
        var ids = resolved ? new HashSet<Guid>()
            : candidates.Where(c => c.PartOfSpeechCode == "verb").Select(c => identityOwners[c]).ToHashSet();
        foreach(var id in await db.DictionaryQueryCandidates.Where(c => c.OperationId == root.Id && c.WordLexemeId.HasValue)
            .Select(c => c.WordLexemeId!.Value).ToArrayAsync(token)) ids.Add(id);
        if (resolved) ids = await SelectLemmaOwnersAsync(db, root, ids, token);
        var context = new List<DictionaryVerbCoreContext>();
        foreach(var id in ids.Order())
        {
            var owner = await GraphAsync(db,id,token) ?? throw new DictionaryAiProviderException("context_changed");
            if (owner.Word.LanguageId != root.LearningLanguageId) throw new DictionaryAiProviderException("context_changed");
            if (BlockedCore(owner, root.ReferenceLanguageId)
                || await CorrectionAdmissionAsync(db, owner.Id, root.ReferenceLanguageId, token) is not null)
                throw new DictionaryAiProviderException("pending_review");
            context.Add(new(Ref(owner.Id,"lexeme"),owner.Word.Text,LazyVariant(owner),
                owner.Senses.OrderBy(s => s.DisplayOrder).Select(s => LazySense(s,root.ReferenceLanguageId)).ToArray()));
        }
        var request = new DictionaryVerbCoreRequest(resolved ? context.First().Lemma : root.NormalizedQueryText,
            resolved ? "de" : RootRequest(root).QueryLanguage,
            "de","en","de-verb-v1",page.PageReference,page.PageNumber,context);
        DictionaryLazyContract.ValidateRequest(request);
        return request;
    }

    private static DictionaryAiGrammarProfile SelectGrammar(DictionaryAiGrammarProfile p,
        DictionaryGrammarSelector selector, string? senseRef) => new(
        selector.Section=="classification"?p.Classification:[],
        selector.Section=="principal_parts"?p.PrincipalParts:[],
        selector.Section=="active_slot"?p.ActiveParadigms.Where(x => x.Mood==selector.Mood&&x.Tense==selector.Tense
            &&x.Person==selector.Person&&x.Number==selector.Number).ToArray():[],
        selector.Section=="sense_valency"?p.SenseValency.Where(x => x.SenseRef==senseRef).ToArray():[]);

    private object BuildLazyDetails(WordLexeme owner, DictionaryQueryJob job, Guid reference)
    {
        if (DictionaryLazyContract.IsSenseDetails(job.SchemaVersion))
        {
            var sense = owner.Senses.SingleOrDefault(s => s.Id==job.WordSenseId)
                ?? throw new DictionaryAiProviderException("context_changed");
            var context = new DictionaryAiEnrichmentContext(Ref(owner.Id,"lexeme"),owner.Word.Text,"verb",
                Kind(owner.EntryKind),[LazySense(sense,reference)]);
            var relations = owner.LexicalRelations.Where(r => r.SourceSenseId==sense.Id)
                .Select(r => new DictionaryAiExistingRelation(Ref(r.Id,"relation"),Ref(sense.Id,"sense"),r.RelationType,
                    new(r.TargetText,"de",null,null))).ToArray();
            if(job.SchemaVersion==DictionaryLazyContract.DetailsV3Schema)
                return new DictionarySenseDetailsV3Request(owner.Word.Text,"de","de","en","de-verb-v1",LazyVariant(owner),context,relations,
                    TranslationDefinitionContext(owner,reference).Where(d=>d.SenseRef==Ref(sense.Id,"sense")).ToArray())
                    {ExistingDetailsReady=SenseDetailsReady(owner,sense.Id,reference),DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy};
            if(job.SchemaVersion==DictionaryLazyContract.DetailsV2Schema)
                return new DictionarySenseDetailsV2Request(owner.Word.Text,"de","de","en","de-verb-v1",LazyVariant(owner),context,relations,
                    sense.Definitions.SingleOrDefault(d=>d.LanguageId==reference) is {} definition
                        ? new(Ref(sense.Id,"sense"),"en",definition.DefinitionText,DefinitionRevision(owner,sense.Id,reference)) : null)
                    {ExistingDetailsReady=SenseDetailsReady(owner,sense.Id,reference)};
            return new DictionarySenseDetailsRequest(owner.Word.Text,"de","de","en","de-verb-v1",LazyVariant(owner),context,relations);
        }
        if (job.SchemaVersion==DictionaryLazyContract.GrammarSchema)
        {
            var key=job.RequestKey.Split(':');
            var selector=key[0]=="active_slot"
                ?new DictionaryGrammarSelector("active_slot",key[1],key[2],key[3],key[4]=="none"?null:key[4])
                :new DictionaryGrammarSelector(job.RequestKey);
            var sense=job.WordSenseId.HasValue?owner.Senses.Single(s => s.Id==job.WordSenseId):null;
            var senseRef=sense is null?null:Ref(sense.Id,"sense");
            var component=new DictionaryAiComponentContext(Ref(owner.Id,"lexeme"),owner.Word.Text,"verb",Kind(owner.EntryKind),
                sense is null?[]:[new(senseRef!,sense.DefinitionText,"de",sense.UsageNote,sense.RegisterLabel,sense.DomainLabel)]);
            var profiles=owner.GrammarProfiles.Select(p=>new{Entity=p,Data=SelectGrammar(ReadGrammar(p),selector,senseRef)})
                .Where(p=>p.Data.Classification.Count+p.Data.PrincipalParts.Count+p.Data.ActiveParadigms.Count+p.Data.SenseValency.Count>0)
                .Select(p=>new DictionaryAiExistingGrammarProfile(Ref(p.Entity.Id,"profile"),p.Entity.ProfileType,p.Data)).ToArray();
            var forms=owner.Forms.Where(f=>selector.Section=="active_slot"
                ? f.Mood==selector.Mood&&f.Tense==selector.Tense&&f.GrammaticalPerson==selector.Person&&f.GrammaticalNumber==selector.Number
                : selector.Section=="principal_parts"&&f.FormType is "infinitive" or "present_3sg" or "preterite" or "past_participle")
                .Select(f=>new DictionaryAiExistingForm(Ref(f.Id,"form"),
                    new(f.FormText,f.FormType,f.Mood,f.Tense,f.GrammaticalPerson,f.GrammaticalNumber))).ToArray();
            return new DictionaryVerbGrammarSectionRequest(owner.Word.Text,"de","de","en","de-verb-v1",
                LazyVariant(owner),selector,new(component,forms,profiles));
        }
        // The existing pronunciation wire requires one sense reference; no other senses/forms are sent.
        var first=owner.Senses.OrderBy(s=>s.DisplayOrder).First();
        return new DictionaryAiPronunciationRequest(owner.Word.Text,"de","de","en","de-verb-v1",
            new(new(Ref(owner.Id,"lexeme"),owner.Word.Text,"verb",Kind(owner.EntryKind),
                [new(Ref(first.Id,"sense"),first.DefinitionText,"de",null,null,null)]),[],
                owner.Pronunciations.Where(p=>p.WordFormId is null).Select(p=>new DictionaryAiExistingPronunciation(
                    Ref(p.Id,"pronunciation"),null,p.Text,"de",p.Ipa,p.Accent,p.Region)).ToArray()));
    }

    private async Task<DictionaryComponentState[]> LazyStatesAsync(
        LexiLoopDbContext db, WordLexeme owner, DictionaryQueryJob job, Guid reference, CancellationToken token)
    {
        DictionaryComponentType type = DictionaryLazyContract.IsSenseDetails(job.SchemaVersion)
            ? DictionaryComponentType.SenseDetails : job.Stage==DictionaryAiStage.GrammarMorphology
                ? DictionaryComponentType.GrammarMorphology : DictionaryComponentType.Pronunciations;
        var sense=type==DictionaryComponentType.SenseDetails?owner.Senses.Single(s=>s.Id==job.WordSenseId):null;
        var refId=type==DictionaryComponentType.SenseDetails?(Guid?)reference:null;
        var state=owner.ComponentStates.SingleOrDefault(s=>s.ComponentType==type&&s.WordSenseId==sense?.Id&&s.ReferenceLanguageId==refId);
        if(state is null)
        {
            state=owner.AddComponentState(type,DictionaryComponentCoverageStatus.Missing,
                DictionaryComponentReviewStatus.Unreviewed,"de-verb-v1",sense,refId);
            db.DictionaryComponentStates.Add(state);
            await db.SaveChangesAsync(token);
        }
        if(job.SchemaVersion==DictionaryLazyContract.DetailsV3Schema)
            return [state,await DefinitionStateAsync(db,owner,sense!,reference,token)];
        if(job.SchemaVersion==DictionaryLazyContract.DetailsV2Schema
            && (owner.ComponentStates.Any(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions&&s.WordSenseId==sense!.Id&&s.ReferenceLanguageId==reference)
                || !sense!.Definitions.Any(d=>d.LanguageId==reference)))
            return [state,await DefinitionStateAsync(db,owner,sense!,reference,token)];
        return [state];
    }

    private static async Task<string> LazyIdentitySiblingStampAsync(LexiLoopDbContext db,WordLexeme owner,CancellationToken token) =>
        JsonSerializer.Serialize((await IdentitySiblingsAsync(db,owner.WordId,owner.PartOfSpeechId,owner.EntryKind,token))
            .Select(s=>new{s.Id,s.WordId,s.PartOfSpeechId,s.EntryKind,s.LexemeKey,Identity=ReadIdentity(s)}),Json);

    private async Task<string> LazyJobContextAsync(LexiLoopDbContext db,DictionaryQueryOperation root,
        DictionaryQueryJob job,WordLexeme? owner,object request,CancellationToken token)
    {
        var scopeStates=owner?.ComponentStates.Where(s=>job.WordSenseId.HasValue
            ? s.WordSenseId==job.WordSenseId
            : s.WordSenseId is null).OrderBy(s=>s.Id).Select(s=>new{s.Id,s.ComponentType,s.WordSenseId,
                s.ReferenceLanguageId, ContentRevision=job.Stage==DictionaryAiStage.GrammarMorphology&&job.RequestKey!="owner"?0:s.ContentRevision,
                ReviewedRevision=job.Stage==DictionaryAiStage.GrammarMorphology&&job.RequestKey!="owner"?(int?)0:s.ReviewedRevision,
                ReviewBlocked=s.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected}).ToArray();
        var body=JsonSerializer.Serialize(new{schemaVersion=DictionaryLazyContract.IsReferenceDefinition(job.SchemaVersion)?"lexiloop-query-job-context-v4":"lexiloop-query-job-context-v3",

            providerPolicy=new{OpenAiDictionaryPolicy.ModelRoutingVersion,
                OpenAiDictionaryPolicy.FocusedTimingVersion,
                generation=OpenAiDictionaryPolicy.ModelFor(job.SchemaVersion,models: models),
                verification=OpenAiDictionaryPolicy.ModelFor(job.SchemaVersion,true,models)},
            binding=new{candidateId=job.CandidateId,wordLexemeId=owner?.Id,wordSenseId=job.WordSenseId,
                requestKey=job.RequestKey,root.LearningLanguageId,root.ReferenceLanguageId,
                expectedLexicalIdentity=owner is null?null:ReadIdentity(owner),componentRevisions=scopeStates,
                identitySiblingSnapshot=owner is null?null:await LazyIdentitySiblingStampAsync(db,owner,token),
                referenceMap=references.OrderBy(p=>p.Key).Select(p=>new{reference=p.Value,
                    entityKind=p.Value.Split('_')[0],entityId=p.Key}).ToArray()},request},Json);
        if(DictionaryLazyContract.IsReferenceDefinition(job.SchemaVersion))
        {
            var value=System.Text.Json.Nodes.JsonNode.Parse(body)!.AsObject();
            value["definitionProfile"]=DictionaryLazyContract.IsTranslationDefinition(job.SchemaVersion) ? DictionaryLazyContract.TranslationDefinitionProfile : DictionaryLazyContract.DefinitionProfile;
            body=value.ToJsonString(Json);
        }
        body = models.BindResearchContext(body);
        BoundedJson(body,262144);
        if (request is DictionaryVerbOwnerResolutionRequest)
        {
            var value = System.Text.Json.Nodes.JsonNode.Parse(body)!.AsObject();
            value["resolutionPolicy"] = DictionaryLazyContract.ResolutionPolicy;
            body = value.ToJsonString(Json);
        }
        if (DictionaryLazyContract.AllowsPendingDefinitionSets(request))
        {
            var value = System.Text.Json.Nodes.JsonNode.Parse(body)!.AsObject();
            value["definitionSetPolicy"] = DictionaryLazyContract.PendingDefinitionSetsPolicy;
            body = value.ToJsonString(Json);
        }
        body = models.BindResearchContext(body);
        BoundedJson(body,262144);
        return body;
    }

    private async Task<(DictionaryQueryOperation Root,DictionaryQueryJob Job)> ValidateLazyWorkAsync(
        LexiLoopDbContext db,QueryOwnedWork owned,CancellationToken token)
    {
        RequireQueryAllocation();
        if(queryGate?.Ready!=true)throw new DictionaryAiProviderException("provider_suspended");
        var root=await OwnedQueryRootAsync(db,owned.RootId,token);
        var job=await db.DictionaryQueryJobs.SingleAsync(j=>j.Id==owned.JobId&&j.OperationId==root.Id,token);
        if(root.LimitsVersion!=DictionaryQueryCapacity.LimitsVersion
            ||root.ExecutionState is not (DictionaryQueryExecutionState.Queued or DictionaryQueryExecutionState.Running)
            ||clock.UtcNow>=root.ExpiresAtUtc||job.State!=DictionaryQueryJobState.InProgress
            ||job.WorkItemId!=owned.Work.Permit.WorkItemId||job.SchemaVersion!=owned.Work.Scope.SchemaVersion
            ||KindText(job.Stage)!=owned.Work.Scope.Stage||job.DeadlineAtUtc<=clock.UtcNow||!await OwnedAsync(db,owned.Work,token))
            throw new DictionaryAiProviderException("work_not_owned");
        if(!SameJson(root.ContextJson,await QueryContextAsync(db,RootRequest(root),token)))
            throw new DictionaryAiProviderException("context_changed");
        using var snapshot=JsonDocument.Parse(WithoutCoreQuality(job.ContextJson!));
        references.Clear();
        foreach(var r in snapshot.RootElement.GetProperty("binding").GetProperty("referenceMap").EnumerateArray())
            references.Add(r.GetProperty("entityId").GetGuid(),r.GetProperty("reference").GetString()!);
        var owner=job.WordLexemeId.HasValue?await GraphAsync(db,job.WordLexemeId.Value,token):null;
        object request=owner is null
            ?await BuildLazyPageAsync(db,root,job,await db.DictionaryQueryPages.SingleAsync(p=>p.Id==job.PageId,token),token)
            :BuildLazyDetails(owner,job,root.ReferenceLanguageId);
        if(owner is not null&&await CorrectionAdmissionAsync(db,owner.Id,root.ReferenceLanguageId,token) is not null)
            throw new DictionaryAiProviderException("pending_review");
        var current=await LazyJobContextAsync(db,root,job,owner,request,token);
        if(!SameJson(WithoutCoreQuality(job.ContextJson!),current))
            throw new DictionaryAiProviderException("context_changed");
        return(root,job);
    }
}
