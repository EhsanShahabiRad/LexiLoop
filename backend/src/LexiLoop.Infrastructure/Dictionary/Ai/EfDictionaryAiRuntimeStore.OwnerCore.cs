using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static DictionaryVerbCoreRequest? CorePageRequest(object request) => request switch
    {
        DictionaryVerbCoreV2Request versioned => versioned.ToLegacy(),
        DictionaryVerbCoreRequest core => core,
        _ => null
    };

    private async Task<IReadOnlyList<DictionaryAiIdentityCandidate>> CachedOwnerMappingsAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        if (request.QueryLanguage != "de") return [];
        return (await DiscoverIdentityCoreAsync(db, request, token))
            .Where(c => c.PartOfSpeechCode == "verb" && c.LexicalIdentity is not null).ToArray();
    }

    private async Task SeedMappedOwnersAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryPage page, IReadOnlyList<DictionaryAiIdentityCandidate> owners, CancellationToken token)
    {
        if (owners.Count > 64) throw new DictionaryAiProviderException("candidate_limit");
        foreach (var (owner, index) in owners.Select((value, index) => (value, index)))
        {
            var candidate = new DictionaryQueryCandidate(root.Id, page.Id, index + 1, owner.CandidateRef,
                owner.Lemma, "verb", Enum.Parse<LexicalEntryKind>(owner.EntryKind, true),
                owner.LexicalIdentity!.ProfileVersion, owner.LexicalIdentity.VariantCode, clock.UtcNow);
            candidate.Bind(identityOwners[owner], clock.UtcNow);
            db.DictionaryQueryCandidates.Add(candidate);
        }
        await Task.CompletedTask;
    }

    private sealed record LemmaPage(string Lemma, string Continuation, int PageNumber);

    private static async Task<LemmaPage[]> LemmaPagesAsync(LexiLoopDbContext db, Guid rootId, CancellationToken token)
    {
        var rows = await (from job in db.DictionaryQueryJobs
            join page in db.DictionaryQueryPages on job.PageId equals (Guid?)page.Id
            where job.OperationId == rootId && page.PageKind == "verb_core"
                && page.State == DictionaryQueryPageState.Committed && job.ContextJson != null
            select new { job.ContextJson, page.Continuation, page.PageNumber }).ToArrayAsync(token);
        return rows.Select(row =>
        {
            using var json = JsonDocument.Parse(row.ContextJson!);
            return new LemmaPage(json.RootElement.GetProperty("request").GetProperty("queryText").GetString()!,
                row.Continuation!, row.PageNumber);
        }).GroupBy(row => row.Lemma, StringComparer.Ordinal).Select(g => g.MaxBy(p => p.PageNumber)!).ToArray();
    }

    private async Task<HashSet<Guid>> SelectLemmaOwnersAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        HashSet<Guid> ids, CancellationToken token)
    {
        var failed = await db.DictionaryQueryCandidates.Where(c => c.OperationId == root.Id
            && (c.State == DictionaryQueryCandidateState.Failed || c.State == DictionaryQueryCandidateState.Blocked))
            .Select(c => c.WordLexemeId).ToArrayAsync(token);
        var owners = new List<WordLexeme>();
        foreach (var id in ids.Where(id => !failed.Contains(id)).Order())
            owners.Add(await GraphAsync(db, id, token) ?? throw new DictionaryAiProviderException("context_changed"));
        var history = await LemmaPagesAsync(db, root.Id, token);
        var groups = owners.GroupBy(o => o.Word.Text, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        var initial = groups.FirstOrDefault(g => !history.Any(p => p.Lemma == g.Key)
            && g.Any(o => !UsableCore(o, root.ReferenceLanguageId)));
        var more = history.Where(p => p.Continuation == "more").OrderBy(p => p.PageNumber)
            .Select(p => groups.FirstOrDefault(g => g.Key == p.Lemma)).FirstOrDefault(g => g is not null);
        var selected = initial ?? more ?? throw new DictionaryAiProviderException("context_changed");
        var selectedOwners = initial is null ? selected.ToArray()
            : selected.Where(o => !UsableCore(o, root.ReferenceLanguageId)).ToArray();
        if (selectedOwners.Length > 4) throw new DictionaryAiProviderException("context_limit");
        return selectedOwners.Select(o => o.Id).ToHashSet();
    }

    private async Task<DictionaryQueryOperation?> SharedOwnerOperationAsync(LexiLoopDbContext db,
        IReadOnlyList<DictionaryAiIdentityCandidate> owners, Guid learning, Guid reference, CancellationToken token)
    {
        if (owners.Count == 0) return null;
        var ids = owners.Select(o => identityOwners[o]).ToHashSet();
        var roots = await db.DictionaryQueryOperations.Where(r => r.AllocationId == queryAllocation!.AllocationId
            && r.LearningLanguageId == learning && r.ReferenceLanguageId == reference
            && r.ExpiresAtUtc > clock.UtcNow && r.LimitsVersion == DictionaryQueryCapacity.LimitsVersion
            && (r.ExecutionState == DictionaryQueryExecutionState.Queued || r.ExecutionState == DictionaryQueryExecutionState.Running))
            .ToArrayAsync(token);
        foreach (var active in roots)
        {
            var bound = await db.DictionaryQueryCandidates.Where(c => c.OperationId == active.Id && c.WordLexemeId.HasValue
                && (c.State == DictionaryQueryCandidateState.Pending || c.State == DictionaryQueryCandidateState.Working))
                .Select(c => c.WordLexemeId!.Value).ToArrayAsync(token);
            if (ids.IsSubsetOf(bound) && SameJson(active.ContextJson, await QueryContextAsync(db, RootRequest(active), token)))
                return active;
        }
        return null;
    }
}
