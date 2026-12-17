using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private const string QueryContract = "lexiloop-query-operation-v3";
    private readonly DictionaryQueryDiscoveryContract pageContract = new();

    private static bool SameJson(string left, string right) =>
        JsonNode.DeepEquals(JsonNode.Parse(left), JsonNode.Parse(right));

    private static void BoundedJson(string json, int maximum)
    {
        if (new UTF8Encoding(false, true).GetByteCount(json) > maximum)
            throw new DictionaryAiProviderException("context_limit");
    }

    private static DictionaryResolutionRequest RootRequest(DictionaryQueryOperation root) =>
        new(root.NormalizedQueryText, root.QueryLanguageId == root.LearningLanguageId ? "de" : "en", "de", "en");

    private async Task<IReadOnlyList<DictionaryAiIdentityExistingLexeme>> QueryExistingDataAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        var discovered = await DiscoverIdentityCoreAsync(db, request, token);
        if (discovered.Count > DictionaryQueryCapacity.MaximumCandidates)
            throw new DictionaryAiProviderException("context_limit");
        return discovered.Select(item => new DictionaryAiIdentityExistingLexeme(item.ExistingLexemeRef!,
            item.Lemma, item.PartOfSpeechCode, item.EntryKind, item.LexicalIdentity)).ToArray();
    }

    private Task<IReadOnlyList<DictionaryResolutionMatchDto>> QueryMatchesAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token) =>
        new EfDictionaryLookupService(db, queryUser ?? throw new DictionaryAiProviderException("allocation_inactive"))
            .FindAsync(new(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", clock.UtcNow), token);

    private async Task<string> QueryContextAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        var (learning, reference) = await LanguagesAsync(db, token);
        var search = Word.NormalizeSearch(request.Text);
        var candidates = await DiscoverIdentityCoreAsync(db, request, token);
        var owners = new List<object>();
        foreach (var candidate in candidates.OrderBy(item => identityOwners[item]))
        {
            var owner = (await GraphAsync(db, identityOwners[candidate], token))!;
            var forms = owner.Forms.Where(form => request.QueryLanguage == "de" && form.SearchText == search)
                .OrderBy(form => form.Id).ToArray();
            var bindings = new List<object>();
            foreach (var translation in owner.Senses.SelectMany(sense => sense.Translations)
                .Where(item => item.TargetLanguageId == reference).OrderBy(item => item.Id))
            {
                var targetForms = await db.WordForms.AsNoTracking()
                    .Where(form => form.WordLexeme.Word.LanguageId == reference
                        && (translation.TargetWordLexemeId.HasValue
                            ? form.WordLexemeId == translation.TargetWordLexemeId
                            : translation.TargetWordId.HasValue && form.WordLexeme.WordId == translation.TargetWordId)
                        && (request.QueryLanguage == "de" || form.SearchText == search))
                    .OrderBy(form => form.Id)
                    .Select(form => new { form.Id, WordId = form.WordLexeme.WordId,
                        form.WordLexemeId, LanguageId = form.WordLexeme.Word.LanguageId,
                        form.NormalizedFormText, SearchFormText = form.SearchText }).ToArrayAsync(token);
                var targetWordMatches = translation.TargetWordId.HasValue
                    && await db.Words.AnyAsync(word => word.Id == translation.TargetWordId && word.SearchText == search, token);
                if (request.QueryLanguage == "en" && translation.SearchTranslationText != search
                    && targetForms.Length == 0 && !targetWordMatches) continue;
                bindings.Add(new { translation.SenseId, TranslationId = translation.Id, translation.TargetLanguageId,
                    translation.NormalizedTranslationText, translation.SearchTranslationText,
                    translation.TargetWordId, translation.TargetWordLexemeId, translation.ReferenceDefinitionText, translation.ReferenceDefinitionSourceId, TargetForms = targetForms });
            }
            var pending = await db.DictionaryCorrectionProposals.AsNoTracking()
                .Where(item => item.WordLexemeId == owner.Id && item.ReferenceLanguageId == reference
                    && item.Status == DictionaryCorrectionStatus.Pending)
                .OrderBy(item => item.Id).Select(item => item.Id).ToArrayAsync(token);
            var ownerContext = JsonSerializer.SerializeToNode(new
            {
                WordLexemeId = owner.Id, owner.WordId, NormalizedLemma = owner.Word.NormalizedText,
                owner.PartOfSpeechId, candidate.PartOfSpeechCode, EntryKind = Kind(owner.EntryKind), owner.LexemeKey,
                LexicalIdentity = ReadIdentity(owner), candidate.MatchType,
                MatchedFormIds = forms.Select(form => form.Id).ToArray(),
                SourceBindings = forms.Select(form => new { form.Id, form.WordLexemeId,
                    form.NormalizedFormText, SearchFormText = form.SearchText }).ToArray(),
                ReferenceBindings = bindings,
                ManualBlocks = CoreStates(owner, reference).Where(state => state.ReviewStatus is
                    DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected)
                    .OrderBy(state => state.Id).Select(state => new { ComponentStateId = state.Id,
                        ComponentType = KindText(state.ComponentType), SenseId = state.WordSenseId,
                        state.ReferenceLanguageId, state.ContentRevision, ReviewStatus = KindText(state.ReviewStatus) }).ToArray(),
                PendingReviewIds = pending
            }, Json)!.AsObject();
            var resolved = await ResolvedUncertaintyIdsAsync(db, owner.Id, reference, token);
            if (resolved.Length != 0) ownerContext.Add("resolvedUncertaintyReviewIds", JsonSerializer.SerializeToNode(resolved, Json));
            owners.Add(ownerContext);
        }
        var json = JsonSerializer.Serialize(new { SchemaVersion = "lexiloop-query-context-v4",
            Query = new { NormalizedQueryText = request.Text,
                QueryLanguageId = request.QueryLanguage == "de" ? learning : reference,
                LearningLanguageId = learning, ReferenceLanguageId = reference, ProfileVersion = "de-verb-v1",
                ContractVersion = QueryContract, ResolutionPolicy = DictionaryLazyContract.ResolutionPolicy,
                ModelRoutingVersion = OpenAiDictionaryPolicy.ModelRoutingVersion,
                MappingModel = models.MappingProfile,
                ContentModel = models.ContentProfile,
                CorePromptVersion = OpenAiDictionaryPolicy.CorePromptVersion,
                CompactCorePromptVersion = OpenAiDictionaryPolicy.Prompt(DictionaryLazyContract.CoreV3Schema, models),
                CompactQualityPromptVersion = OpenAiDictionaryPolicy.Prompt(DictionaryAiCoreQualityContract.TranslationDefinitionSchema, models),
                FocusedTimingVersion = OpenAiDictionaryPolicy.FocusedTimingVersion,
                GrammarPromptVersion = OpenAiDictionaryPolicy.GrammarPromptVersion,
                UnknownCostPolicy = AllowsUnsettledHistory ? DevelopmentDictionaryAi.UnknownCostPolicyVersion : null,
                ResolutionPromptVersion = OpenAiDictionaryPolicy.ResolutionPromptVersion,
                FocusedPromptVersion = OpenAiDictionaryPolicy.FocusedPromptVersion,
                CoreQualityPolicy = DictionaryAiCoreQualityContract.CompactBundlePolicy,
                ReferenceDefinitionPolicy = DictionaryLazyContract.DefinitionProfile,
                ReferenceDefinitionPromptVersion = OpenAiDictionaryPolicy.ReferenceDefinitionPromptVersion,
                ReferenceQualityPromptVersion = DictionaryAiCoreQualityContract.ReferencePromptVersion,
                CoreSchema = DictionaryLazyContract.CoreV3Schema, DetailsSchema = DictionaryLazyContract.DetailsV3Schema,
                TranslationDefinitionPolicy=DictionaryLazyContract.TranslationDefinitionProfile,
                DefinitionSetPolicy=DictionaryLazyContract.PendingDefinitionSetsPolicy,
                TranslationDefinitionPromptVersion=OpenAiDictionaryPolicy.TranslationDefinitionPromptVersion,
                TranslationDefinitionQualityPromptVersion=DictionaryAiCoreQualityContract.TranslationDefinitionPromptVersion }, Owners = owners }, Json);
        json = models.BindResearchContext(json);
        BoundedJson(json, 131072);
        return json;
    }

    private static string KindText<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private async Task<string> QueryJobContextAsync(LexiLoopDbContext db, DictionaryQueryOperation root,
        DictionaryQueryJob job, DictionaryQueryCandidate? candidate, WordLexeme? owner, object request, CancellationToken token)
    {
        var siblings = owner is null ? [] : await IdentitySiblingsAsync(db, owner.WordId, owner.PartOfSpeechId, owner.EntryKind, token);
        var body = JsonSerializer.Serialize(new { SchemaVersion = "lexiloop-query-job-context-v3",
            Binding = new { CandidateId = candidate?.Id, WordLexemeId = owner?.Id,
                root.LearningLanguageId, root.ReferenceLanguageId,
                ExpectedLexicalIdentity = request is DictionaryAiIdentityStageRequest stageRequest
                    ? stageRequest.LexicalIdentity : owner is null
                    ? candidate is null ? null : new DictionaryAiLexicalIdentity(candidate.IdentityProfile!, candidate.VariantCode!)
                    : ReadIdentity(owner),
                ComponentRevisions = owner?.ComponentStates.OrderBy(state => state.Id).Select(state => new
                { ComponentStateId = state.Id, ComponentType = KindText(state.ComponentType), SenseId = state.WordSenseId,
                    state.ReferenceLanguageId, state.ContentRevision, state.ReviewedRevision,
                    ProfileVersion = state.CompletenessProfileVersion, ReviewStatus = KindText(state.ReviewStatus) }).ToArray() ?? [],
                IdentitySiblingSnapshot = siblings.OrderBy(item => item.Id).Select(item => new
                { WordLexemeId = item.Id, item.WordId, item.PartOfSpeechId, EntryKind = Kind(item.EntryKind),
                    item.LexemeKey, LexicalIdentity = ReadIdentity(item) }).ToArray(),
                ReferenceMap = references.OrderBy(pair => pair.Key).Select(pair => new
                { Reference = pair.Value, EntityKind = pair.Value.Split('_')[0], EntityId = pair.Key }).ToArray() },
            Request = request }, Json);
        BoundedJson(body, 262144);
        return body;
    }

    private async Task<bool> QueryStorageFitsAsync(LexiLoopDbContext db, string newJson, CancellationToken token, string? replacing = null)
    {
        var size = await db.Database.SqlQuery<long>($"""
            SELECT COALESCE((SELECT sum(octet_length(context_json::text)) FROM dictionary_query_operations),0)::bigint
                 + COALESCE((SELECT sum(octet_length(context_json::text)) FROM dictionary_query_jobs),0)::bigint
                 + octet_length(CAST(CAST({newJson} AS jsonb) AS text))::bigint
                 - COALESCE(octet_length(CAST(CAST({replacing} AS jsonb) AS text)),0)::bigint AS "Value"
            """).SingleAsync(token);
        return size <= 134217728;
    }
}
