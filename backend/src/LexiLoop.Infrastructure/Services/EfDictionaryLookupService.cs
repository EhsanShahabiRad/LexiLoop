using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed partial class EfDictionaryLookupService(
    LexiLoopDbContext dbContext,
    ICurrentUserService currentUserService) : IDictionaryLookupService
{
    public async Task<DictionaryLookupResultDto> LookupAsync(
        DictionaryLookupRequest request,
        CancellationToken cancellationToken = default)
    {
        var sourceLanguageCode = NormalizeLanguageCode(request.SourceLanguage);
        var targetLanguageCode = NormalizeLanguageCode(request.TargetLanguage);
        var identityText = Word.Normalize(request.Text);
        var searchText = Word.NormalizeSearch(request.Text);

        if (sourceLanguageCode == targetLanguageCode)
        {
            throw new ApplicationValidationException("Source and target languages must be different.");
        }

        var sourceLanguage = await GetLanguageAsync(sourceLanguageCode, cancellationToken);
        var targetLanguage = await GetLanguageAsync(targetLanguageCode, cancellationToken);
        var languagePair = request.LanguagePairId.HasValue
            ? await GetCurrentUserLanguagePairAsync(
                request.LanguagePairId.Value,
                sourceLanguage.Id,
                targetLanguage.Id,
                cancellationToken)
            : null;

        var candidates = await GetLookupCandidatesAsync(
            sourceLanguage.Id,
            identityText,
            searchText,
            cancellationToken);

        if (candidates.Count == 0)
        {
            return new DictionaryLookupResultDto(
                identityText,
                sourceLanguage.Code,
                targetLanguage.Code,
                true,
                false,
                []);
        }

        var lexemes = await GetLexemeGraphsAsync(
            candidates.Select(candidate => candidate.WordLexemeId).ToArray(),
            targetLanguage.Id,
            cancellationToken);

        var savedTranslationIds = languagePair is null
            ? new HashSet<Guid>()
            : await GetSavedTranslationIdsAsync(languagePair.Id, cancellationToken);

        return await ToLookupResultAsync(
            identityText,
            sourceLanguage,
            targetLanguage,
            candidates,
            lexemes,
            savedTranslationIds,
            cancellationToken);
    }

    private async Task<Language> GetLanguageAsync(string code, CancellationToken cancellationToken)
    {
        var language = await dbContext.Languages
            .AsNoTracking()
            .SingleOrDefaultAsync(existing => existing.Code == code && existing.IsActive, cancellationToken);

        return language ?? throw new ApplicationValidationException($"Language '{code}' is not supported.");
    }

    private async Task<IReadOnlyList<LookupCandidate>> GetLookupCandidatesAsync(
        Guid sourceLanguageId,
        string identityText,
        string searchText,
        CancellationToken cancellationToken)
    {
        var headwordMatches = await dbContext.WordLexemes
            .AsNoTracking()
            .Where(lexeme => lexeme.Word.LanguageId == sourceLanguageId
                && lexeme.Word.SearchText == searchText)
            .Select(lexeme => new
            {
                WordLexemeId = lexeme.Id,
                IsExactIdentity = lexeme.Word.NormalizedText == identityText
            })
            .ToArrayAsync(cancellationToken);

        var formMatches = await dbContext.WordForms
            .AsNoTracking()
            .Where(form => form.WordLexeme.Word.LanguageId == sourceLanguageId
                && form.SearchText == searchText)
            .Select(form => new
            {
                form.WordLexemeId,
                WordFormId = form.Id,
                IsExactIdentity = form.NormalizedFormText == identityText
            })
            .ToArrayAsync(cancellationToken);

        var candidatesByLexemeId = new Dictionary<Guid, LookupCandidate>();

        foreach (var match in headwordMatches)
        {
            var candidate = GetOrCreateCandidate(candidatesByLexemeId, match.WordLexemeId);
            candidate.IsHeadwordMatch = true;
            candidate.IsExactHeadwordMatch |= match.IsExactIdentity;
        }

        foreach (var match in formMatches)
        {
            var candidate = GetOrCreateCandidate(candidatesByLexemeId, match.WordLexemeId);
            candidate.MatchedFormIds.Add(match.WordFormId);
            candidate.IsExactFormMatch |= match.IsExactIdentity;
        }

        return candidatesByLexemeId.Values.ToArray();
    }

    private async Task<IReadOnlyDictionary<Guid, WordLexeme>> GetLexemeGraphsAsync(
        IReadOnlyCollection<Guid> wordLexemeIds,
        Guid targetLanguageId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.WordLexemes
            .Include(lexeme => lexeme.Word)
            .Include(lexeme => lexeme.Senses)
                .ThenInclude(sense => sense.Translations.Where(
                    translation => translation.TargetLanguageId == targetLanguageId))
            .Include(lexeme => lexeme.Senses).ThenInclude(sense => sense.Definitions.Where(d => d.LanguageId == targetLanguageId))
            .Include(lexeme => lexeme.ComponentStates.Where(s => s.ComponentType == DictionaryComponentType.SenseDefinitions && s.ReferenceLanguageId == targetLanguageId))
            .Include(lexeme => lexeme.ExampleSentences.Where(
                example => example.TargetLanguageId == null
                    || example.TargetLanguageId == targetLanguageId))
            .Include(lexeme => lexeme.Forms)
            .Include(lexeme => lexeme.GrammarProfiles)
            .Include(lexeme => lexeme.Pronunciations)
            .AsNoTracking()
            .Where(lexeme => wordLexemeIds.Contains(lexeme.Id));

        if (dbContext.Database.IsRelational())
        {
            query = query.AsSplitQuery();
        }

        var lexemes = await query.ToArrayAsync(cancellationToken);

        return lexemes.ToDictionary(lexeme => lexeme.Id);
    }

    private async Task<UserLanguagePair> GetCurrentUserLanguagePairAsync(
        Guid languagePairId,
        Guid sourceLanguageId,
        Guid targetLanguageId,
        CancellationToken cancellationToken)
    {
        var languagePair = await dbContext.UserLanguagePairs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                existing => existing.Id == languagePairId && existing.UserId == currentUserService.UserId,
                cancellationToken);

        if (languagePair is null)
        {
            throw new ApplicationValidationException("Language pair was not found for the current user.");
        }

        if (languagePair.SourceLanguageId != sourceLanguageId || languagePair.TargetLanguageId != targetLanguageId)
        {
            throw new ApplicationValidationException("Lookup languages must match the selected language pair.");
        }

        return languagePair;
    }

    private async Task<IReadOnlySet<Guid>> GetSavedTranslationIdsAsync(
        Guid languagePairId,
        CancellationToken cancellationToken)
    {
        var ids = await dbContext.UserMeanings
            .AsNoTracking()
            .Where(userMeaning => userMeaning.LanguagePairId == languagePairId)
            .Select(userMeaning => userMeaning.SenseTranslationId)
            .ToArrayAsync(cancellationToken);

        return ids.ToHashSet();
    }

    private async Task<DictionaryLookupResultDto> ToLookupResultAsync(
        string queryText,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyList<LookupCandidate> candidates,
        IReadOnlyDictionary<Guid, WordLexeme> lexemesById,
        IReadOnlySet<Guid> savedTranslationIds,
        CancellationToken cancellationToken)
    {
        var candidateByLexemeId = candidates.ToDictionary(candidate => candidate.WordLexemeId);
        var availableLexemes = lexemesById.Values
            .Where(lexeme => candidateByLexemeId.ContainsKey(lexeme.Id))
            .ToArray();

        var partOfSpeechIds = availableLexemes
            .Where(lexeme => lexeme.PartOfSpeechId.HasValue)
            .Select(lexeme => lexeme.PartOfSpeechId!.Value)
            .Distinct()
            .ToArray();

        var partOfSpeechById = await dbContext.PartsOfSpeech
            .AsNoTracking()
            .Where(partOfSpeech => partOfSpeechIds.Contains(partOfSpeech.Id))
            .ToDictionaryAsync(partOfSpeech => partOfSpeech.Id, cancellationToken);

        var matches = availableLexemes
            .Select(lexeme => new
            {
                Lexeme = lexeme,
                Candidate = candidateByLexemeId[lexeme.Id]
            })
            .OrderByDescending(item => item.Candidate.IsHeadwordMatch)
            .ThenByDescending(item => item.Candidate.IsExactHeadwordMatch)
            .ThenByDescending(item => item.Candidate.IsExactFormMatch)
            .ThenBy(item => item.Lexeme.Word.Text)
            .ThenBy(item => item.Lexeme.DisplayOrder)
            .ThenBy(item => item.Lexeme.Id)
            .Select(item => ToLexemeMatchDto(
                queryText,
                sourceLanguage,
                targetLanguage,
                item.Lexeme,
                item.Candidate,
                savedTranslationIds,
                partOfSpeechById))
            .ToArray();

        return new DictionaryLookupResultDto(
            queryText,
            sourceLanguage.Code,
            targetLanguage.Code,
            true,
            matches.Length > 0,
            matches);
    }

    private static DictionaryLexemeMatchDto ToLexemeMatchDto(
        string queryText,
        Language sourceLanguage,
        Language targetLanguage,
        WordLexeme lexeme,
        LookupCandidate candidate,
        IReadOnlySet<Guid> savedTranslationIds,
        IReadOnlyDictionary<Guid, PartOfSpeech> partOfSpeechById)
    {
        PartOfSpeech? partOfSpeech = null;
        if (lexeme.PartOfSpeechId.HasValue)
        {
            partOfSpeechById.TryGetValue(lexeme.PartOfSpeechId.Value, out partOfSpeech);
        }

        var forms = lexeme.Forms
            .OrderBy(form => form.DisplayOrder)
            .ThenBy(form => form.FormType)
            .ThenBy(form => form.FormText)
            .ThenBy(form => form.Id)
            .Select(ToWordFormDto)
            .ToArray();

        var matchedFormIds = lexeme.Forms
            .Where(form => candidate.MatchedFormIds.Contains(form.Id))
            .OrderBy(form => form.DisplayOrder)
            .ThenBy(form => form.FormType)
            .ThenBy(form => form.FormText)
            .ThenBy(form => form.Id)
            .Select(form => form.Id)
            .ToArray();

        var senses = lexeme.Senses
            .OrderBy(sense => sense.DisplayOrder)
            .ThenBy(sense => sense.DefinitionText)
            .ThenBy(sense => sense.Id)
            .Select(sense => ToWordSenseDto(
                sense,
                lexeme.ExampleSentences,
                targetLanguage,
                savedTranslationIds))
            .ToArray();

        var grammarProfiles = lexeme.GrammarProfiles
            .OrderBy(profile => profile.ProfileType)
            .ThenBy(profile => profile.Id)
            .Select(ToGrammarProfileDto)
            .ToArray();

        var pronunciations = lexeme.Pronunciations
            .OrderBy(pronunciation => pronunciation.Text)
            .ThenBy(pronunciation => pronunciation.Ipa)
            .ThenBy(pronunciation => pronunciation.Id)
            .Select(ToPronunciationDto)
            .ToArray();

        var lexemeExamples = lexeme.ExampleSentences
            .Where(example => example.SenseId is null
                && (example.TargetLanguageId is null || example.TargetLanguageId == targetLanguage.Id))
            .OrderBy(example => example.DisplayOrder)
            .ThenBy(example => example.SourceSentence)
            .ThenBy(example => example.Id)
            .Select(ToExampleSentenceDto)
            .ToArray();

        var lexemeDto = new DictionaryLexemeDto(
            lexeme.Id,
            lexeme.PartOfSpeechId,
            partOfSpeech?.Code,
            partOfSpeech?.Name,
            lexeme.EntryKind.ToString(),
            lexeme.LexemeKey,
            lexeme.CoverageStatus,
            lexeme.DisplayOrder,
            senses,
            forms,
            grammarProfiles,
            pronunciations,
            lexemeExamples);

        return new DictionaryLexemeMatchDto(
            candidate.IsHeadwordMatch ? "headword" : "inflected_form",
            queryText,
            matchedFormIds,
            new DictionaryWordDto(
                lexeme.Word.Id,
                lexeme.Word.Text,
                lexeme.Word.NormalizedText,
                sourceLanguage.Code),
            lexemeDto);
    }

    private static WordSenseDto ToWordSenseDto(
        WordSense sense,
        IEnumerable<ExampleSentence> examples,
        Language targetLanguage,
        IReadOnlySet<Guid> savedTranslationIds)
    {
        var labels = DictionarySenseMetadata.Read(sense);
        var definition = sense.Definitions.SingleOrDefault(d => d.LanguageId == targetLanguage.Id);
        var state = sense.WordLexeme.ComponentStates.SingleOrDefault(s => s.ComponentType == DictionaryComponentType.SenseDefinitions
            && s.WordSenseId == sense.Id && s.ReferenceLanguageId == targetLanguage.Id);
        var current = definition is not null && (state is null || state.CoverageStatus == DictionaryComponentCoverageStatus.Complete
            && state.ReviewedRevision == state.ContentRevision && state.CompletenessProfileVersion == "reference-definition-v1"
            && state.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
            && (state.NextReviewAtUtc is null || state.NextReviewAtUtc > DateTime.UtcNow));
        return new WordSenseDto(
            sense.Id,
            sense.DefinitionText,
            sense.UsageNote,
            labels.RegisterLabel,
            labels.DomainLabel,
            sense.DisplayOrder,
            sense.Translations
                .Where(translation => translation.TargetLanguageId == targetLanguage.Id)
                .OrderBy(translation => translation.DisplayOrder)
                .ThenBy(translation => translation.TranslationText)
                .ThenBy(translation => translation.Id)
                .Select(translation => new SenseTranslationDto(
                    translation.Id,
                    targetLanguage.Code,
                    translation.TranslationText,
                    translation.NormalizedTranslationText,
                    translation.UsageNote,
                    translation.RegisterLabel,
                    translation.DisplayOrder,
                    savedTranslationIds.Contains(translation.Id))
                {
                    ReferenceDefinition = TranslationDefinitionCurrent(sense,translation,targetLanguage.Id)
                        ? new(targetLanguage.Code,translation.ReferenceDefinitionText!) : null,
                    ReferenceDefinitionStatus = TranslationDefinitionCurrent(sense,translation,targetLanguage.Id) ? "ready"
                        : translation.ReferenceDefinitionText is not null || state?.CompletenessProfileVersion=="translation-definition-v1"
                            && state.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected ? "needs_review" : "missing"
                })
                .ToArray(),
            examples
                .Where(example => example.SenseId == sense.Id
                    && (example.TargetLanguageId is null || example.TargetLanguageId == targetLanguage.Id))
                .OrderBy(example => example.DisplayOrder)
                .ThenBy(example => example.SourceSentence)
                .ThenBy(example => example.Id)
                .Select(ToExampleSentenceDto)
                .ToArray())
        {
            ReferenceDefinition = current ? new(targetLanguage.Code, definition!.DefinitionText) : null,
            ReferenceDefinitionStatus = current ? "ready" : definition is not null || state?.ReviewStatus is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected
                ? "needs_review" : "missing"
        };
    }

    private static bool TranslationDefinitionCurrent(WordSense sense,SenseTranslation translation,Guid reference)
    {
        var state=sense.WordLexeme.ComponentStates.SingleOrDefault(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions
            && s.WordSenseId==sense.Id && s.ReferenceLanguageId==reference);
        return translation.TargetLanguageId==reference && translation.ReferenceDefinitionText is not null
            && translation.ReferenceDefinitionSourceId.HasValue && state is not null
            && state.CompletenessProfileVersion=="translation-definition-v1" && state.CoverageStatus==DictionaryComponentCoverageStatus.Complete
            && state.ReviewedRevision==state.ContentRevision
            && state.ReviewStatus is DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified
            && (state.NextReviewAtUtc is null || state.NextReviewAtUtc>DateTime.UtcNow);
    }

    private static ExampleSentenceDto ToExampleSentenceDto(ExampleSentence example)
    {
        return new ExampleSentenceDto(
            example.Id,
            example.SenseId,
            example.SenseTranslationId,
            example.SourceSentence,
            example.NormalizedSourceSentence,
            example.TranslatedSentence,
            example.NormalizedTranslatedSentence,
            example.DifficultyLevel,
            example.Note,
            example.DisplayOrder);
    }

    private static WordFormDto ToWordFormDto(WordForm form)
    {
        return new WordFormDto(
            form.Id,
            form.FormType,
            form.FormText,
            form.NormalizedFormText,
            form.Tense,
            form.Mood,
            form.GrammaticalPerson,
            form.GrammaticalNumber,
            form.GrammaticalGender,
            form.GrammaticalCase,
            form.Degree,
            form.GrammarNote,
            form.FeaturesJson,
            form.DisplayOrder);
    }

    private static GrammarProfileDto ToGrammarProfileDto(WordGrammarProfile profile)
    {
        return new GrammarProfileDto(
            profile.Id,
            profile.ProfileType,
            profile.CoverageStatus,
            profile.Article,
            profile.GrammaticalGender,
            profile.PrimaryAuxiliaryVerb,
            profile.IsIrregular,
            profile.IsReflexive,
            profile.IsSeparable,
            profile.Transitivity,
            profile.ConjugationClass,
            profile.Notes,
            profile.FeaturesJson);
    }

    private static PronunciationDto ToPronunciationDto(Pronunciation pronunciation)
    {
        return new PronunciationDto(
            pronunciation.Id,
            pronunciation.WordFormId,
            pronunciation.Text,
            pronunciation.NormalizedText,
            pronunciation.Ipa,
            pronunciation.Accent,
            pronunciation.Region,
            pronunciation.AudioUrl,
            pronunciation.AudioFormat,
            pronunciation.FeaturesJson);
    }

    private static LookupCandidate GetOrCreateCandidate(
        IDictionary<Guid, LookupCandidate> candidatesByLexemeId,
        Guid wordLexemeId)
    {
        if (!candidatesByLexemeId.TryGetValue(wordLexemeId, out var candidate))
        {
            candidate = new LookupCandidate(wordLexemeId);
            candidatesByLexemeId.Add(wordLexemeId, candidate);
        }

        return candidate;
    }

    private static string NormalizeLanguageCode(string code)
    {
        return string.IsNullOrWhiteSpace(code)
            ? throw new ApplicationValidationException("Language code is required.")
            : code.Trim().ToLowerInvariant();
    }

    private sealed class LookupCandidate(Guid wordLexemeId)
    {
        public Guid WordLexemeId { get; } = wordLexemeId;

        public bool IsHeadwordMatch { get; set; }

        public bool IsExactHeadwordMatch { get; set; }

        public bool IsExactFormMatch { get; set; }

        public HashSet<Guid> MatchedFormIds { get; } = [];
    }
}
