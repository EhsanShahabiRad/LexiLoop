using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static async Task<bool> HasResolutionPageAsync(LexiLoopDbContext db, Guid rootId, CancellationToken token) =>
        await db.DictionaryQueryJobs.AnyAsync(j => j.OperationId == rootId
            && j.SchemaVersion == DictionaryLazyContract.ResolutionSchema && j.State == DictionaryQueryJobState.Completed, token)
        || await db.DictionaryQueryOperations.AnyAsync(r => r.Id == rootId && r.QueryLanguageId == r.LearningLanguageId, token)
            && await db.DictionaryQueryCandidates.AnyAsync(c => c.OperationId == rootId && c.WordLexemeId.HasValue, token);

    private async Task CommitVerbResolutionAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryJob job, DictionaryAiStageWork work, DictionaryVerbResolutionResult result,
        Guid source, CancellationToken token)
    {
        var originalCount = result.Data!.Candidates.Count;
        result = DictionaryAiCoreQualityContract.ApprovedOwnerMappings(work, result);
        var partial = result.Data!.Candidates.Count != originalCount;
        var page = await db.DictionaryQueryPages.SingleAsync(p => p.Id == job.PageId && p.OperationId == root.Id, token);
        var candidates = await db.DictionaryQueryCandidates.Where(c => c.OperationId == root.Id).ToListAsync(token);
        var novel = 0;
        foreach (var item in result.Data!.Candidates)
        {
            var identity = new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, item.VariantCode);
            var kind = Enum.Parse<LexicalEntryKind>(item.EntryKind, true);
            var part = await db.PartsOfSpeech.Where(p => p.Code == "verb").Select(p => p.Id).SingleAsync(token);
            var lemma = Word.Normalize(item.Lemma);
            var siblings = await db.WordLexemes.Where(o => o.Word.LanguageId == root.LearningLanguageId
                && o.Word.NormalizedText == lemma && o.PartOfSpeechId == part && o.EntryKind == kind)
                .Select(o => o.Id).ToArrayAsync(token);
            var compatible = new List<WordLexeme>();
            var unknownSibling = false;
            foreach (var id in siblings)
            {
                var existing = (await GraphAsync(db,id,token))!;
                unknownSibling |= ReadIdentity(existing) is null;
                if (ReadIdentity(existing) == identity || ReadIdentity(existing) is null && siblings.Length == 1)
                    compatible.Add(existing);
            }
            if (compatible.Count > 1 || compatible.Count == 0 && siblings.Length > 0
                && unknownSibling)
                throw new DictionaryAiProviderException("ambiguous_canonical_identity");
            WordLexeme owner;
            if (compatible.Count == 1)
            {
                owner = compatible[0];
                await ValidateQueryOwnerEvidenceAsync(db,owner,identity,true,token);
            }
            else
            {
                var candidate = new DictionaryAiIdentityCandidate(item.Lemma,"verb",item.EntryKind,item.MatchType,
                    root.NormalizedQueryText,item.Reference,null,identity);
                var mappings = await CommitIdentitiesAsync(db,new(DictionaryAiIdentityContract.Schema("query_resolution"),
                    "query_resolution","completed",new(result.Data.InputKind,[candidate]),[],null),work,
                    root.LearningLanguageId,root.ReferenceLanguageId,source,token,addInferredForm:false);
                await db.SaveChangesAsync(token);
                owner = (await GraphAsync(db,mappings.Single().Owner,token))!;
            }
            if (await CoverageConflictAsync(db,owner.Id,null,clock.UtcNow,token))
                throw new DictionaryAiProviderException("work_not_owned");
            if (BlockedCore(owner,root.ReferenceLanguageId)
                || await CorrectionAdmissionAsync(db,owner.Id,root.ReferenceLanguageId,token) is not null)
                throw new DictionaryAiProviderException("pending_review");
            if (item.MatchedForm is { } form && AddAtomicForm(db,owner,form,source)
                && work.Request is not DictionaryVerbOwnerResolutionRequest)
            {
                var states = await EnsureStatesAsync(db,owner,"grammar_morphology",root.ReferenceLanguageId,token);
                foreach (var state in states) await UpdateLazyStateAsync(db,state,source,true,false,false,token);
            }
            var bound = candidates.SingleOrDefault(c => c.WordLexemeId == owner.Id);
            if (bound is null)
            {
                if (candidates.Count >= 64) throw new DictionaryAiProviderException("candidate_limit");
                bound = new(root.Id,page.Id,candidates.Count+1,item.Reference,item.Lemma,"verb",kind,
                    identity.ProfileVersion,identity.VariantCode,clock.UtcNow);
                bound.Bind(owner.Id,clock.UtcNow);candidates.Add(bound);db.DictionaryQueryCandidates.Add(bound);novel++;
            }
            if (UsableCore(owner,root.ReferenceLanguageId)) bound.MarkUsable(clock.UtcNow);
            await db.SaveChangesAsync(token);
        }
        await CheckQueryBudgetAsync(db,root,job,0,0,0,token);
        var missing = candidates.Any(c => c.State != DictionaryQueryCandidateState.Usable);
        // Identity enumeration is finished; the root may still need its separately owned initial core page.
        page.Commit(true,novel,result.Data.Candidates.Count-novel,source,clock.UtcNow);
        root.AcceptPage(page.PageNumber,!missing,candidates.Count,clock.UtcNow);
        if (partial) root.RecordFailure("pending_review", clock.UtcNow);
        if (missing) await AddLazyPageAsync(db,root,root.NextPageNumber,token);
    }
}
