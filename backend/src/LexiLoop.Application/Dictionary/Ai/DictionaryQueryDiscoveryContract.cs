using System.Text;
using System.Text.Json;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryQueryDiscoveryRequest(
    string QueryText, string QueryLanguage, string LearningLanguage, string ReferenceLanguage,
    string CompletenessProfileVersion, string PageReference, int PageNumber,
    int MaxCandidates, int RemainingCandidateSlots,
    IReadOnlyList<DictionaryAiIdentityExistingLexeme> SeenCandidates,
    IReadOnlyList<DictionaryAiIdentityExistingLexeme> ExistingData)
{
    public string SchemaVersion => DictionaryQueryDiscoveryContract.SchemaVersion;
    public string Stage => "query_resolution";
}

public sealed record DictionaryQueryDiscoveryData(
    string InputKind, string PageReference, int PageNumber, string Continuation,
    IReadOnlyList<DictionaryAiIdentityCandidate> Candidates);

public sealed record DictionaryQueryDiscoveryResult(
    string SchemaVersion, string Stage, string Status, DictionaryQueryDiscoveryData? Data,
    IReadOnlyList<JsonElement> CorrectionProposals, string? ReasonCode);

public sealed record DictionaryQueryDiscoveryPage(
    IReadOnlyList<DictionaryAiIdentityCandidate> NovelCandidates, int DuplicateCount, bool Exhausted);

public interface IDictionaryQueryDiscoveryProvider
{
    Task<DictionaryQueryDiscoveryResult> DiscoverPageAsync(
        DictionaryQueryDiscoveryRequest request, CancellationToken cancellationToken = default);
}

public sealed class DictionaryQueryDiscoveryContract
{
    public const string SchemaVersion = "lexiloop-ai-query-discovery-page-v3";
    public const string PromptVersion = "lexiloop-openai-query-discovery-page-prompt-v3-r2";
    public const string LimitsVersion = DictionaryQueryCapacity.LimitsVersion;
    private readonly DictionaryAiIdentityContract identity = new();
    private static readonly DictionaryAiComponentContractGuard Guard = new(
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262144),
        ["de", "en"], ["adjective", "adverb", "interjection", "numeral",
            "pronoun", "noun", "verb", "adposition", "function_word", "phrase"]);
    private static readonly HashSet<string> SafeReasons =
        ["invalid_input", "unsupported_profile", "unsupported_identity", "ambiguous_canonical_identity", "invalid_candidate", "invalid_references", "invalid_provider_json", "provider_refusal", "provider_unavailable", "provider_suspended", "persistence_unavailable", "context_limit", "context_changed", "not_query_bound", "work_not_owned", "lease_expired", "candidate_limit", "page_limit", "queue_capacity", "retention_capacity", "rate_limit", "deadline_exceeded", "cancelled", "no_supported_result", "correction_required", "pending_review", "chain_budget_limit", "job_cost_limit", "run_cost_limit", "usage_mismatch", "unknown_billing", "non_advancing_page", "cursor_invalid", "allocation_inactive"];

    public void ValidateRequest(DictionaryQueryDiscoveryRequest request)
    {
        if (request is null || request.SeenCandidates is null || request.ExistingData is null
            || request.PageNumber is < 1 or > DictionaryQueryCapacity.MaximumPages || request.PageReference != "page_" + request.PageNumber
            || request.SeenCandidates.Count >= DictionaryQueryCapacity.MaximumCandidates
            || request.ExistingData.Count > DictionaryQueryCapacity.MaximumCandidates
            || request.RemainingCandidateSlots != DictionaryQueryCapacity.MaximumCandidates - request.SeenCandidates.Count
            || request.MaxCandidates != Math.Min(4, request.RemainingCandidateSlots))
            throw Reject("invalid_input");
        ValidateContext(request, request.ExistingData);
        ValidateContext(request, request.SeenCandidates);
        if (request.SeenCandidates.Select(Key).Distinct(StringComparer.Ordinal).Count() != request.SeenCandidates.Count)
            throw Reject("invalid_references");
        ValidateUnicode(request.QueryText);
        foreach (var candidate in request.SeenCandidates.Concat(request.ExistingData)) ValidateUnicode(candidate.Lemma);
        if (new UTF8Encoding(false, true).GetByteCount(JsonSerializer.Serialize(request, DictionaryAiIdentityContract.Json)) > 262144)
            throw Reject("context_limit");
    }

    public DictionaryQueryDiscoveryResult ReadResponse(DictionaryQueryDiscoveryRequest request, string json)
    {
        if (json is null || json.Length > 32768) throw Reject("invalid_provider_json");
        var result = Guard.ReadJson<DictionaryQueryDiscoveryResult>(json);
        ValidateResult(request, result);
        return result;
    }

    public DictionaryQueryDiscoveryPage ValidateResult(
        DictionaryQueryDiscoveryRequest request, DictionaryQueryDiscoveryResult result)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != "query_resolution"
            || result.CorrectionProposals is null || result.CorrectionProposals.Count != 0
            || result.Status is not ("completed" or "uncertain" or "unsupported_input" or "unavailable"))
            throw Reject("invalid_candidate");
        if (result.Status != "completed")
        {
            if (result.Data is not null || result.ReasonCode is null || !SafeReasons.Contains(result.ReasonCode))
                throw Reject("invalid_candidate");
            return new([], 0, false);
        }
        var page = result.Data;
        if (result.ReasonCode is not null || page is null || page.Candidates is null
            || page.PageNumber != request.PageNumber || page.PageReference != request.PageReference
            || page.Continuation is not ("more" or "exhausted")
            || page.InputKind is not ("word" or "phrase_or_expression")
            || page.Candidates.Count > request.MaxCandidates)
            throw Reject("invalid_candidate");
        if (page.Candidates.Count > 0)
        {
            if (page.Candidates.Any(candidate => candidate is null || string.IsNullOrEmpty(candidate.Lemma)))
                throw Reject("invalid_candidate");
            foreach (var candidate in page.Candidates) ValidateUnicode(candidate.Lemma);
            var relevant = request.ExistingData.Where(owner => page.Candidates.Any(candidate =>
                owner.Lemma.Normalize(NormalizationForm.FormC) == candidate.Lemma.Normalize(NormalizationForm.FormC)
                && owner.PartOfSpeechCode == candidate.PartOfSpeechCode && owner.EntryKind == candidate.EntryKind)).ToArray();
            if (relevant.Length > 16) throw Reject("ambiguous_canonical_identity");
            var resolved = ResolveLegacyOwnerViews(relevant, page.Candidates);
            var legacy = Legacy(request, resolved);
            identity.ValidateResult(legacy, new(legacy.SchemaVersion, legacy.Stage, "completed",
                new(page.InputKind, page.Candidates), [], null));
        }
        var seen = request.SeenCandidates.Select(Key).ToHashSet(StringComparer.Ordinal);
        var novel = page.Candidates.Where(candidate => !seen.Contains(Key(candidate))).ToArray();
        var duplicates = page.Candidates.Count - novel.Length;
        var exhausted = page.Continuation == "exhausted";
        if (!exhausted && (novel.Length != 4 || duplicates != 0)
            || page.Candidates.Count != 0 && novel.Length == 0
            || page.Candidates.Count == 0 && !exhausted)
            throw Reject("non_advancing_page");
        if (request.SeenCandidates.Count + novel.Length > DictionaryQueryCapacity.MaximumCandidates) throw Reject("candidate_limit");
        return new(novel, duplicates, exhausted);
    }

    // A discovery response can establish a scoped identity for an explicitly selected legacy owner.
    // This view is never written back to canonical metadata and does not relax the old v2 reader.
    private static IReadOnlyList<DictionaryAiIdentityExistingLexeme> ResolveLegacyOwnerViews(
        IReadOnlyList<DictionaryAiIdentityExistingLexeme> owners,
        IReadOnlyList<DictionaryAiIdentityCandidate> candidates)
    {
        var resolved = new Dictionary<string, DictionaryAiLexicalIdentity>(StringComparer.Ordinal);
        foreach (var candidate in candidates.Where(item => item.PartOfSpeechCode == "verb"))
        {
            var siblings = owners.Where(owner => owner.Lemma.Normalize(NormalizationForm.FormC)
                == candidate.Lemma.Normalize(NormalizationForm.FormC)
                && owner.PartOfSpeechCode == candidate.PartOfSpeechCode
                && owner.EntryKind == candidate.EntryKind).ToArray();
            if (candidate.ExistingLexemeRef is null)
            {
                if (siblings.Any(owner => owner.LexicalIdentity is null))
                    throw Reject("ambiguous_canonical_identity");
                continue;
            }
            var selected = siblings.SingleOrDefault(owner => owner.Reference == candidate.ExistingLexemeRef);
            if (selected?.LexicalIdentity is not null || selected is null) continue;
            if (siblings.Length != 1) throw Reject("ambiguous_canonical_identity");
            var proposed = candidate.LexicalIdentity ?? throw Reject("unsupported_identity");
            proposed.Validate();
            if (!resolved.TryAdd(selected.Reference, proposed))
                throw Reject("duplicate_candidate");
        }
        return owners.Select(owner => resolved.TryGetValue(owner.Reference, out var proposed)
            ? owner with { LexicalIdentity = proposed } : owner).ToArray();
    }

    private void ValidateContext(DictionaryQueryDiscoveryRequest request,
        IReadOnlyList<DictionaryAiIdentityExistingLexeme> owners)
    {
        identity.ValidateRequest(Legacy(request, []));
        foreach (var batch in owners.Chunk(16)) identity.ValidateRequest(Legacy(request, batch));
        if (owners.Select(owner => owner.Reference).Distinct(StringComparer.Ordinal).Count() != owners.Count)
            throw Reject("invalid_references");
    }

    private static DictionaryAiIdentityQueryRequest Legacy(DictionaryQueryDiscoveryRequest request,
        IReadOnlyList<DictionaryAiIdentityExistingLexeme> owners) =>
        new(request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
            request.CompletenessProfileVersion, owners);

    private static string Key(DictionaryAiIdentityExistingLexeme candidate) =>
        Key(candidate.Lemma, candidate.PartOfSpeechCode, candidate.EntryKind, candidate.LexicalIdentity);

    private static string Key(DictionaryAiIdentityCandidate candidate) =>
        Key(candidate.Lemma, candidate.PartOfSpeechCode, candidate.EntryKind, candidate.LexicalIdentity);

    private static string Key(string lemma, string part, string kind, DictionaryAiLexicalIdentity? identity) =>
        JsonSerializer.Serialize(new { Lemma = lemma.Normalize(NormalizationForm.FormC), Part = part, Kind = kind, Identity = identity },
            DictionaryAiIdentityContract.Json);

    private static void ValidateUnicode(string value)
    {
        try
        {
            if (new UTF8Encoding(false, true).GetByteCount(value) > 1024) throw Reject("invalid_input");
        }
        catch (EncoderFallbackException) { throw Reject("invalid_input"); }
    }

    private static DictionaryAiContractException Reject(string reason) => new(reason);
}
