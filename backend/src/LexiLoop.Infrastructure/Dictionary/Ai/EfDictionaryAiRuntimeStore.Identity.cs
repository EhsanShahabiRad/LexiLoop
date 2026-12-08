using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryAiIdentityRuntimeStore
{
    private readonly Dictionary<DictionaryAiIdentityCandidate, Guid> identityOwners = [];
    private readonly DictionaryAiIdentityContract identityContract = new();
    private static readonly string[] CoverageSchemas =
        [DictionaryCoreCoverageContract.SchemaVersion, DictionaryAiIdentityContract.CoverageSchema,
            DictionaryCoreCoverageDiagnosticsContract.SchemaVersion];
    private static readonly JsonSerializerOptions IdentityJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 16
    };

    public Guid? IdentityOwnerId(DictionaryAiIdentityCandidate candidate) =>
        identityOwners.TryGetValue(candidate, out var id) ? id : null;

    public async Task<IReadOnlyList<DictionaryAiIdentityCandidate>> DiscoverIdentityAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken)
    {
        await using var db = Open();
        return await DiscoverIdentityCoreAsync(db, request, cancellationToken);
    }

    private async Task<IReadOnlyList<DictionaryAiIdentityCandidate>> DiscoverIdentityCoreAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        var (learning, reference) = await LanguagesAsync(db, token);
        var text = Word.NormalizeSearch(request.Text);
        var query = db.WordLexemes.Include(item => item.Word).Include(item => item.GrammarProfiles).AsQueryable()
            .Where(item => item.Word.LanguageId == learning);
        if (request.QueryLanguage == "de")
            query = query.Where(item => item.Word.SearchText == text || item.Forms.Any(form => form.SearchText == text));
        else
            query = query.Where(item => item.Senses.Any(sense => sense.Translations.Any(translation =>
                translation.TargetLanguageId == reference && (translation.SearchTranslationText == text
                    || db.WordForms.Any(form => form.SearchText == text && form.WordLexeme.Word.LanguageId == reference
                        && (form.WordLexemeId == translation.TargetWordLexemeId
                            || !translation.TargetWordLexemeId.HasValue && form.WordLexeme.WordId == translation.TargetWordId))
                    || db.Words.Any(word => word.Id == translation.TargetWordId && word.SearchText == text)))));
        var owners = await query.OrderBy(item => item.Id).ToArrayAsync(token);
        var parts = await db.PartsOfSpeech.ToDictionaryAsync(item => item.Id, item => item.Code, token);
        var candidates = new List<DictionaryAiIdentityCandidate>();
        foreach (var owner in owners)
        {
            if (!owner.PartOfSpeechId.HasValue || !parts.TryGetValue(owner.PartOfSpeechId.Value, out var part)) continue;
            var value = new DictionaryAiIdentityCandidate(owner.Word.Text, part, Kind(owner.EntryKind),
                request.QueryLanguage == "en" ? "reference_translation"
                    : owner.Word.SearchText == text ? "headword" : "inflected_form", request.Text,
                "candidate_" + (candidates.Count + 1), Ref(owner.Id, "lexeme"), ReadIdentity(owner));
            identityOwners[value] = owner.Id;
            candidates.Add(value);
        }
        return candidates;
    }

    private async Task<DictionaryAiIdentityQueryRequest> IdentityQueryAsync(
        LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        var discovered = await DiscoverIdentityCoreAsync(db, request, token);
        if (discovered.Count > 16) throw new DictionaryAiProviderException("context_limit");
        return new(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1",
            discovered.Select(item => new DictionaryAiIdentityExistingLexeme(item.ExistingLexemeRef!,
                item.Lemma, item.PartOfSpeechCode, item.EntryKind, item.LexicalIdentity)).ToArray());
    }

    public async Task<bool> IdentityCoreReadyAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken)
    {
        await using var db = Open();
        var candidates = await DiscoverIdentityCoreAsync(db, request, cancellationToken);
        if (candidates.Count == 0) return false;
        var owners = candidates.Select(candidate => identityOwners[candidate]).ToArray();
        var reference = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync(cancellationToken);
        var usable = await db.WordLexemes.Where(item => owners.Contains(item.Id)
            && item.Senses.Any(sense => sense.Translations.Any(translation => translation.TargetLanguageId == reference
                && translation.TranslationText != ""))).CountAsync(cancellationToken);
        return usable == owners.Length;
    }

    public async Task<DictionaryAiStageWork?> AcquireIdentityAsync(
        DictionaryResolutionRequest request, DictionaryAiIdentityCandidate? candidate,
        string stage, DateTime deadlineUtc, CancellationToken cancellationToken)
    {
        if (stage == "query_resolution")
        {
            await using var check = Open();
            var text = Word.Normalize(request.Text);
            var now = clock.UtcNow;
            if (await check.DictionaryAiWorkItems.AnyAsync(item => item.Stage == DictionaryAiStage.QueryResolution
                && item.NormalizedQueryText == text
                && check.Languages.Any(language => language.Id == item.QueryLanguageId && language.Code == request.QueryLanguage)
                && (item.Status == DictionaryAiWorkStatus.Pending
                    || item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseExpiresAtUtc > now), cancellationToken))
                return null;
        }
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await AcquireCoreAsync(request, null, stage, deadlineUtc, cancellationToken, candidate, true);
            }
            catch (Exception exception) when (attempt < 12 && clock.UtcNow < deadlineUtc
                && FindDatabaseException(exception) is Npgsql.PostgresException { SqlState: "40001" })
            {
                await Task.Delay(10, cancellationToken);
            }
            catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
            {
                throw new DictionaryAiProviderException("persistence_unavailable");
            }
        }
    }

    private async Task<WordLexeme> FindIdentityOwnerAsync(
        LexiLoopDbContext db, DictionaryAiIdentityCandidate candidate, Guid language, CancellationToken token)
    {
        if (candidate is null || candidate.PartOfSpeechCode != "verb" || candidate.LexicalIdentity is null
            || !identityOwners.TryGetValue(candidate, out var id))
            throw new DictionaryAiProviderException("canonical_identity_required");
        candidate.LexicalIdentity.Validate();
        var owner = await GraphAsync(db, id, token);
        if (owner is null || owner.Word.LanguageId != language || owner.Word.NormalizedText != Word.Normalize(candidate.Lemma)
            || owner.EntryKind != Enum.Parse<LexicalEntryKind>(candidate.EntryKind, true)
            || ReadIdentity(owner) != candidate.LexicalIdentity)
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        var same = await IdentitySiblingsAsync(db, owner.WordId, owner.PartOfSpeechId, owner.EntryKind, token);
        if (same.Any(item => ReadIdentity(item) is null)
            || same.Count(item => ReadIdentity(item) == candidate.LexicalIdentity) != 1)
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        return owner;
    }

    private static DictionaryAiLexicalIdentity? ReadIdentity(WordLexeme lexeme)
    {
        if (lexeme.FeaturesJson is null) return null;
        try
        {
            using var document = JsonDocument.Parse(lexeme.FeaturesJson, new JsonDocumentOptions { MaxDepth = 16 });
            if (!document.RootElement.TryGetProperty("lexiloopIdentity", out var value)) return null;
            var identity = value.Deserialize<DictionaryAiLexicalIdentity>(IdentityJson);
            identity?.Validate();
            if (identity is null) return null;
            var separable = identity.VariantCode == "separable_prefix_stress";
            foreach (var profile in lexeme.GrammarProfiles)
            {
                if (profile.IsSeparable.HasValue && profile.IsSeparable.Value != separable) return null;
                if (profile.FeaturesJson is null) continue;
                using var grammar = JsonDocument.Parse(profile.FeaturesJson);
                if (!grammar.RootElement.TryGetProperty("profile", out var body)
                    || !body.TryGetProperty("classification", out var features)
                    || features.ValueKind != JsonValueKind.Array) continue;
                foreach (var feature in features.EnumerateArray())
                    if (feature.TryGetProperty("key", out var key) && key.GetString() == "separability"
                        && feature.GetProperty("assessmentStatus").GetString() == "known")
                    {
                        var values = feature.GetProperty("values").EnumerateArray().Select(item => item.GetString()).ToArray();
                        if (values.Length != 1 || values[0] != (separable ? "separable" : "non_separable")) return null;
                    }
            }
            return identity;
        }
        catch (Exception exception) when (exception is JsonException or DictionaryAiContractException
            or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static Task<WordLexeme[]> IdentitySiblingsAsync(
        LexiLoopDbContext db, Guid word, Guid? part, LexicalEntryKind kind, CancellationToken token) =>
        db.WordLexemes.Include(item => item.GrammarProfiles)
            .Where(item => item.WordId == word && item.PartOfSpeechId == part && item.EntryKind == kind)
            .OrderBy(item => item.Id).ToArrayAsync(token);

    private static async Task<string> IdentitySiblingStampAsync(
        LexiLoopDbContext db, WordLexeme lexeme, CancellationToken token) =>
        JsonSerializer.Serialize((await IdentitySiblingsAsync(db, lexeme.WordId, lexeme.PartOfSpeechId, lexeme.EntryKind, token))
            .Select(item => new { item.Id, item.WordId, item.PartOfSpeechId, item.EntryKind, item.LexemeKey, item.FeaturesJson,
                Identity = ReadIdentity(item),
                Grammar = item.GrammarProfiles.OrderBy(profile => profile.Id)
                    .Select(profile => new { profile.Id, profile.IsSeparable, profile.FeaturesJson }) }), Json);

    private DictionaryAiIdentityStageRequest BuildIdentityRequest(
        DictionaryResolutionRequest request, WordLexeme lexeme, string stage, Guid reference)
    {
        var identity = ReadIdentity(lexeme) ?? throw new DictionaryAiProviderException("unsupported_identity");
        return DictionaryAiIdentityStageRequest.Create(BuildRequest(request, lexeme, stage, reference), identity);
    }

    private async Task<IReadOnlyList<(DictionaryAiIdentityCandidate Candidate, Guid Owner)>> CommitIdentitiesAsync(
        LexiLoopDbContext db, DictionaryAiIdentityQueryResult result,
        DictionaryAiStageWork work, Guid learning, Guid reference, Guid source, CancellationToken token, bool addInferredForm = true)
    {
        var mappings = new List<(DictionaryAiIdentityCandidate, Guid)>();
        foreach (var candidate in result.Data!.Candidates)
        {
            if (candidate.PartOfSpeechCode != "verb" || candidate.LexicalIdentity is null)
                throw new DictionaryAiProviderException("unsupported_profile");
            candidate.LexicalIdentity.Validate();
            var text = Word.Normalize(candidate.Lemma);
            var word = db.Words.Local.SingleOrDefault(item => item.LanguageId == learning && item.NormalizedText == text)
                ?? await db.Words.SingleOrDefaultAsync(item => item.LanguageId == learning && item.NormalizedText == text, token);
            if (word is null)
            {
                word = new(text, learning);
                db.Words.Add(word);
            }
            var part = await db.PartsOfSpeech.Where(item => item.Code == "verb").Select(item => item.Id).SingleAsync(token);
            var kind = Enum.Parse<LexicalEntryKind>(candidate.EntryKind, true);
            var stored = await IdentitySiblingsAsync(db, word.Id, part, kind, token);
            var siblings = stored.Concat(db.WordLexemes.Local.Where(item => item.WordId == word.Id
                && item.PartOfSpeechId == part && item.EntryKind == kind)).DistinctBy(item => item.Id).ToArray();
            if (siblings.Any(item => ReadIdentity(item) is null))
                throw new DictionaryAiProviderException("ambiguous_canonical_identity");
            var compatible = siblings.Where(item => ReadIdentity(item) == candidate.LexicalIdentity).ToArray();
            if (compatible.Length > 1) throw new DictionaryAiProviderException("ambiguous_canonical_identity");
            WordLexeme owner;
            if (candidate.ExistingLexemeRef is not null)
            {
                if (!references.Any(item => item.Value == candidate.ExistingLexemeRef)
                    || compatible.Length != 1 || Id(candidate.ExistingLexemeRef) != compatible[0].Id)
                    throw new DictionaryAiProviderException("invalid_references");
                owner = (await GraphAsync(db, compatible[0].Id, token))!;
            }
            else if (compatible.Length == 1)
            {
                owner = (await GraphAsync(db, compatible[0].Id, token)) ?? compatible[0];
            }
            else
            {
                var key = $"ai2:{word.Id:N}:{part:N}:{candidate.EntryKind}:{candidate.LexicalIdentity.ProfileVersion}:{candidate.LexicalIdentity.VariantCode}";
                if (await db.WordLexemes.AnyAsync(item => item.LexemeKey == key, token))
                    throw new DictionaryAiProviderException("ambiguous_canonical_identity");
                owner = word.AddLexeme(part, kind, key,
                    featuresJson: JsonSerializer.Serialize(new { lexiloopIdentity = candidate.LexicalIdentity }, Json), sourceId: source);
                db.WordLexemes.Add(owner);
            }
            if (await CoverageConflictAsync(db, owner.Id, null, clock.UtcNow, token))
                throw new DictionaryAiProviderException("work_not_owned");
            if (addInferredForm && candidate.MatchType == "inflected_form" && work.Scope.QueryLanguage == "de"
                && !work.Scope.QueryText.Any(char.IsWhiteSpace)
                && !owner.Forms.Any(item => item.SearchText == Word.NormalizeSearch(work.Scope.QueryText)))
                db.WordForms.Add(owner.AddForm("inflected", work.Scope.QueryText, sourceId: source));
            await EnsureStatesAsync(db, owner, "sense_inventory", reference, token);
            mappings.Add((candidate, owner.Id));
        }
        return mappings;
    }
}

