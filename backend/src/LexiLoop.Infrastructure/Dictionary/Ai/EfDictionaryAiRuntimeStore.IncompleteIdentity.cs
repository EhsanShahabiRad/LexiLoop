using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private async Task<DictionaryQueryCandidate?> QueryBoundCandidateAsync(
        LexiLoopDbContext db, Guid operationId, Guid ownerId, CancellationToken token)
    {
        var stored = await db.DictionaryQueryCandidates.Where(item => item.OperationId == operationId
            && item.WordLexemeId == ownerId).ToArrayAsync(token);
        var candidates = stored.Concat(db.DictionaryQueryCandidates.Local.Where(item =>
            item.OperationId == operationId && item.WordLexemeId == ownerId)).DistinctBy(item => item.Id).ToArray();
        if (candidates.Length > 1) throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        return candidates.SingleOrDefault();
    }

    private async Task<DictionaryAiLexicalIdentity> QueryEffectiveIdentityAsync(
        LexiLoopDbContext db, Guid operationId, WordLexeme owner,
        DictionaryQueryCandidate? candidate, CancellationToken token)
    {
        var root = db.DictionaryQueryOperations.Local.SingleOrDefault(item => item.Id == operationId)
            ?? await db.DictionaryQueryOperations.SingleAsync(item => item.Id == operationId, token);
        if (owner.Word.LanguageId != root.LearningLanguageId
            || !await db.PartsOfSpeech.AnyAsync(item => item.Id == owner.PartOfSpeechId && item.Code == "verb", token))
            throw new DictionaryAiProviderException("context_changed");
        candidate ??= await QueryIdentityCandidateAsync(db, root, owner, token);
        var canonical = ReadIdentity(owner);
        if (candidate is null)
        {
            if (canonical is null) throw new DictionaryAiProviderException("unsupported_identity");
            await ValidateQueryOwnerEvidenceAsync(db, owner, canonical, false, token);
            return canonical;
        }
        if (candidate.State is DictionaryQueryCandidateState.Failed or DictionaryQueryCandidateState.Blocked
            || candidate.PartOfSpeechCode != "verb"
            || candidate.Lemma != owner.Word.NormalizedText || candidate.EntryKind != owner.EntryKind
            || candidate.WordLexemeId.HasValue && candidate.WordLexemeId != owner.Id
            || canonical is null && candidate.WordLexemeId != owner.Id)
            throw new DictionaryAiProviderException("context_changed");
        if (candidate.OperationId != operationId
            && (await QueryReusableCandidateAsync(db, root, owner, token))?.Id != candidate.Id)
            throw new DictionaryAiProviderException("context_changed");
        var proposed = new DictionaryAiLexicalIdentity(candidate.IdentityProfile!, candidate.VariantCode!);
        proposed.Validate();
        if (canonical is not null && canonical != proposed)
            throw new DictionaryAiProviderException("context_changed");
        await ValidateQueryOwnerEvidenceAsync(db, owner, proposed, canonical is null, token);
        return proposed;
    }

    private async Task<DictionaryQueryCandidate?> QueryIdentityCandidateAsync(
        LexiLoopDbContext db, DictionaryQueryOperation root, WordLexeme owner, CancellationToken token) =>
        await QueryBoundCandidateAsync(db, root.Id, owner.Id, token)
        ?? await QueryReusableCandidateAsync(db, root, owner, token);

    private async Task<DictionaryQueryCandidate?> QueryReusableCandidateAsync(
        LexiLoopDbContext db, DictionaryQueryOperation root, WordLexeme owner, CancellationToken token)
    {
        if (root.DiscoveryState != DictionaryQueryDiscoveryState.NotRequested) return null;
        var proofs = await db.DictionaryQueryJobs.Where(item => item.OperationId == root.Id
            && item.WordLexemeId == owner.Id && item.Purpose == DictionaryQueryJobPurpose.Assessment
            && item.ContextJson != null).ToArrayAsync(token);
        var proofIds = new Dictionary<Guid, DictionaryAiLexicalIdentity>();
        foreach (var proof in proofs.Concat(db.DictionaryQueryJobs.Local.Where(item => item.OperationId == root.Id
            && item.WordLexemeId == owner.Id && item.Purpose == DictionaryQueryJobPurpose.Assessment
            && item.ContextJson is not null)).DistinctBy(item => item.Id))
        {
            using var document = JsonDocument.Parse(proof.ContextJson!);
            var binding = document.RootElement.GetProperty("binding");
            if (document.RootElement.GetProperty("schemaVersion").GetString() != "lexiloop-query-job-context-v3"
                || binding.GetProperty("wordLexemeId").GetGuid() != owner.Id
                || binding.GetProperty("learningLanguageId").GetGuid() != root.LearningLanguageId
                || binding.GetProperty("referenceLanguageId").GetGuid() != root.ReferenceLanguageId)
                throw new DictionaryAiProviderException("context_changed");
            var id = binding.GetProperty("candidateId");
            if (id.ValueKind == JsonValueKind.Null) continue;
            var identity = binding.GetProperty("expectedLexicalIdentity").Deserialize<DictionaryAiLexicalIdentity>(IdentityJson)
                ?? throw new DictionaryAiProviderException("unsupported_identity");
            identity.Validate();
            proofIds[id.GetGuid()] = identity;
        }
        var prior = await db.DictionaryQueryOperations.Where(item => item.Id != root.Id
            && item.NormalizedQueryText == root.NormalizedQueryText && item.QueryLanguageId == root.QueryLanguageId
            && item.LearningLanguageId == root.LearningLanguageId && item.ReferenceLanguageId == root.ReferenceLanguageId
            && item.ProfileVersion == root.ProfileVersion && item.ContractVersion == root.ContractVersion
            && item.LimitsVersion == root.LimitsVersion && item.ExecutionState == DictionaryQueryExecutionState.Closed
            && item.DiscoveryState == DictionaryQueryDiscoveryState.Exhausted && item.CoreCompletedAtUtc != null
            && item.LastFailureCode == null && item.NextDiscoveryReviewAtUtc > clock.UtcNow)
            .OrderByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id).ToArrayAsync(token);
        foreach (var source in prior)
        {
            var candidate = await QueryBoundCandidateAsync(db, source.Id, owner.Id, token);
            if (candidate?.State != DictionaryQueryCandidateState.Usable) continue;
            var identity = new DictionaryAiLexicalIdentity(candidate.IdentityProfile!, candidate.VariantCode!);
            var recorded = proofIds.TryGetValue(candidate.Id, out var expected) && expected == identity;
            if (!recorded && !SameJson(source.ContextJson, root.ContextJson)) continue;
            await ValidateQueryOwnerEvidenceAsync(db, owner, identity, true, token);
            return candidate;
        }
        return null;
    }

    private async Task PersistInheritedQueryProofAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        Guid ownerId, DictionaryQueryCandidate candidate, CancellationToken token)
    {
        var owner = await GraphAsync(db, ownerId, token)
            ?? throw new DictionaryAiProviderException("context_changed");
        var identity = await QueryEffectiveIdentityAsync(db, root.Id, owner, candidate, token);
        var job = db.DictionaryQueryJobs.Local.SingleOrDefault(item => item.OperationId == root.Id
            && item.WordLexemeId == ownerId && item.Purpose == DictionaryQueryJobPurpose.Assessment)
            ?? await db.DictionaryQueryJobs.SingleAsync(item => item.OperationId == root.Id
                && item.WordLexemeId == ownerId && item.Purpose == DictionaryQueryJobPurpose.Assessment, token);
        if (job.ContextJson is not null) return;
        var savedReferences = references.ToArray();
        try
        {
            references.Clear();
            var request = DictionaryAiIdentityStageRequest.Create(BuildCoverageRequest(owner, root.ReferenceLanguageId), identity);
            identityContract.ValidateRequest(request);
            var context = await QueryJobContextAsync(db, root, job, candidate, owner, request, token);
            if (!await QueryStorageFitsAsync(db, context, token))
                throw new DictionaryAiProviderException("retention_capacity");
            // A pending assessment retains its accepted origin before another owned job advances root context.
            db.Entry(job).Property(item => item.ContextJson).CurrentValue = context;
            await db.SaveChangesAsync(token);
        }
        finally
        {
            references.Clear();
            foreach (var pair in savedReferences) references.Add(pair.Key, pair.Value);
        }
    }

    private async Task ValidateQueryOwnerEvidenceAsync(
        LexiLoopDbContext db, WordLexeme owner, DictionaryAiLexicalIdentity identity,
        bool allowLegacy, CancellationToken token)
    {
        identity.Validate();
        var siblings = await IdentitySiblingsAsync(db, owner.WordId, owner.PartOfSpeechId, owner.EntryKind, token);
        var canonical = ReadIdentity(owner);
        if (canonical is not null)
        {
            if (canonical != identity || siblings.Count(item => ReadIdentity(item) == identity) != 1)
                throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        }
        else if (!allowLegacy || siblings.Length != 1 || siblings[0].Id != owner.Id)
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        try
        {
            using (var metadata = OptionalQueryIdentityMetadata(owner.FeaturesJson, false))
            {
                if (metadata is not null && metadata.RootElement.ValueKind == JsonValueKind.Object
                    && metadata.RootElement.TryGetProperty("lexiloopIdentity", out var declared))
                {
                    RejectAmbiguousMetadata(metadata.RootElement, "unsupported_identity");
                    if (declared.ValueKind != JsonValueKind.Null)
                    {
                        var stored = declared.Deserialize<DictionaryAiLexicalIdentity>(IdentityJson)
                            ?? throw new DictionaryAiProviderException("unsupported_identity");
                        stored.Validate();
                        if (stored != identity) throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                    }
                }
            }
            var separable = identity.VariantCode == "separable_prefix_stress";
            foreach (var profile in owner.GrammarProfiles)
            {
                if (profile.IsSeparable.HasValue && profile.IsSeparable.Value != separable)
                    throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                using var grammar = OptionalQueryIdentityMetadata(profile.FeaturesJson, true);
                if (grammar is null || grammar.RootElement.ValueKind != JsonValueKind.Object) continue;
                RejectAmbiguousMetadata(grammar.RootElement, "unsupported_identity");
                if (grammar.RootElement.TryGetProperty("verb_type", out var verb)
                    && verb.ValueKind == JsonValueKind.Object && verb.TryGetProperty("separability", out var separability)
                    && separability.ValueKind == JsonValueKind.String)
                {
                    var value = separability.GetString();
                    if (value is "separable" or "inseparable" or "non_separable"
                        && (value == "separable") != separable)
                        throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                }
                if (!grammar.RootElement.TryGetProperty("profile", out var body)
                    || body.ValueKind != JsonValueKind.Object
                    || !body.TryGetProperty("classification", out var features)
                    || features.ValueKind != JsonValueKind.Array) continue;
                foreach (var feature in features.EnumerateArray())
                {
                    if (feature.ValueKind != JsonValueKind.Object || !feature.TryGetProperty("key", out var key)
                        || key.ValueKind != JsonValueKind.String || key.GetString() != "separability"
                        || feature.GetProperty("assessmentStatus").GetString() != "known") continue;
                    var values = feature.GetProperty("values").EnumerateArray().Select(item => item.GetString()).ToArray();
                    if (values.Length != 1 || values[0] != (separable ? "separable" : "non_separable"))
                        throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or DictionaryAiContractException
            or InvalidOperationException or KeyNotFoundException)
        {
            throw new DictionaryAiProviderException("unsupported_identity");
        }
    }

    private static JsonDocument? OptionalQueryIdentityMetadata(string? json, bool grammar)
    {
        var document = OptionalMetadata(json);
        if (json is null || document?.RootElement.ValueKind == JsonValueKind.Object) return document;
        // Unknown optional blobs carry no identity evidence; recognizable hidden evidence remains fail-closed.
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
            json, "\"(?:[^\"\\\\]|\\\\.)*\""))
        {
            string? value;
            try { value = JsonSerializer.Deserialize<string>(match.Value); }
            catch (JsonException) { continue; }
            if (value == "lexiloopIdentity" || grammar && value == "separability")
            {
                document?.Dispose();
                throw new DictionaryAiProviderException("unsupported_identity");
            }
        }
        return document;
    }
}
