using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfDictionaryLookupService(
    LexiLoopDbContext dbContext,
    ICurrentUserService currentUserService) : IDictionaryLookupService
{
    public async Task<DictionaryLookupResultDto> LookupAsync(
        DictionaryLookupRequest request,
        CancellationToken cancellationToken = default)
    {
        var sourceLanguageCode = NormalizeLanguageCode(request.SourceLanguage, nameof(request.SourceLanguage));
        var targetLanguageCode = NormalizeLanguageCode(request.TargetLanguage, nameof(request.TargetLanguage));
        var normalizedText = Word.Normalize(request.Text);

        if (sourceLanguageCode == targetLanguageCode)
        {
            throw new ApplicationValidationException("Source and target languages must be different.");
        }

        var sourceLanguage = await GetLanguageAsync(sourceLanguageCode, nameof(request.SourceLanguage), cancellationToken);
        var targetLanguage = await GetLanguageAsync(targetLanguageCode, nameof(request.TargetLanguage), cancellationToken);

        var languagePair = request.LanguagePairId.HasValue
            ? await GetCurrentUserLanguagePairAsync(
                request.LanguagePairId.Value,
                sourceLanguage.Id,
                targetLanguage.Id,
                cancellationToken)
            : null;

        var word = await GetWordGraphAsync(sourceLanguage.Id, normalizedText, cancellationToken);

        if (word is null)
        {
            return CreateEmptyResult(sourceLanguage, targetLanguage);
        }

        var savedTranslationIds = languagePair is null
            ? new HashSet<Guid>()
            : await GetSavedTranslationIdsAsync(languagePair.Id, cancellationToken);

        return await ToLookupResultAsync(
            word,
            sourceLanguage,
            targetLanguage,
            savedTranslationIds,
            cancellationToken);
    }

    private async Task<Language> GetLanguageAsync(
        string code,
        string paramName,
        CancellationToken cancellationToken)
    {
        var language = await dbContext.Languages
            .AsNoTracking()
            .SingleOrDefaultAsync(
                existingLanguage => existingLanguage.Code == code && existingLanguage.IsActive,
                cancellationToken);

        return language ?? throw new ApplicationValidationException($"Language '{code}' is not supported.");
    }

    private async Task<Word?> GetWordGraphAsync(
        Guid sourceLanguageId,
        string normalizedText,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Words
            .Include(word => word.Senses)
                .ThenInclude(sense => sense.Translations)
            .Include(word => word.Senses)
                .ThenInclude(sense => sense.ExampleSentences)
            .Include(word => word.Forms)
            .Include(word => word.GrammarProfiles)
            .Include(word => word.Pronunciations)
            .AsNoTracking()
            .Where(word => word.LanguageId == sourceLanguageId && word.NormalizedText == normalizedText);

        return await query.SingleOrDefaultAsync(cancellationToken);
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
                existingLanguagePair =>
                    existingLanguagePair.Id == languagePairId
                    && existingLanguagePair.UserId == currentUserService.UserId,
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
        var savedTranslationIds = await dbContext.UserMeanings
            .AsNoTracking()
            .Where(userMeaning => userMeaning.LanguagePairId == languagePairId)
            .Select(userMeaning => userMeaning.SenseTranslationId)
            .ToArrayAsync(cancellationToken);

        return savedTranslationIds.ToHashSet();
    }

    private static DictionaryLookupResultDto CreateEmptyResult(
        Language sourceLanguage,
        Language targetLanguage)
    {
        return new DictionaryLookupResultDto(
            null,
            sourceLanguage.Code,
            targetLanguage.Code,
            true,
            false,
            []);
    }

    private async Task<DictionaryLookupResultDto> ToLookupResultAsync(
        Word word,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlySet<Guid> savedTranslationIds,
        CancellationToken cancellationToken)
    {
        var partOfSpeechIds = word.Senses
            .Select(sense => sense.PartOfSpeechId)
            .Concat(word.Forms.Select(form => form.PartOfSpeechId))
            .Concat(word.GrammarProfiles.Select(grammarProfile => grammarProfile.PartOfSpeechId))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();

        var partOfSpeechById = await dbContext.PartsOfSpeech
            .AsNoTracking()
            .Where(partOfSpeech => partOfSpeechIds.Contains(partOfSpeech.Id))
            .ToDictionaryAsync(partOfSpeech => partOfSpeech.Id, cancellationToken);

        var senses = word.Senses
            .OrderBy(sense => sense.DisplayOrder)
            .ThenBy(sense => sense.DefinitionText)
            .Select(sense => ToWordSenseDto(word, sense, targetLanguage, savedTranslationIds, partOfSpeechById))
            .ToArray();

        return new DictionaryLookupResultDto(
            new DictionaryWordDto(
                word.Id,
                word.Text,
                word.NormalizedText,
                sourceLanguage.Code,
                word.EntryKind.ToString()),
            sourceLanguage.Code,
            targetLanguage.Code,
            true,
            true,
            senses);
    }

    private static WordSenseDto ToWordSenseDto(
        Word word,
        WordSense sense,
        Language targetLanguage,
        IReadOnlySet<Guid> savedTranslationIds,
        IReadOnlyDictionary<Guid, PartOfSpeech> partOfSpeechById)
    {
        PartOfSpeech? partOfSpeech = null;

        if (sense.PartOfSpeechId.HasValue)
        {
            partOfSpeechById.TryGetValue(sense.PartOfSpeechId.Value, out partOfSpeech);
        }

        return new WordSenseDto(
            sense.Id,
            sense.PartOfSpeechId,
            partOfSpeech?.Code,
            partOfSpeech?.Name,
            sense.DefinitionText,
            sense.UsageNote,
            sense.RegisterLabel,
            sense.DomainLabel,
            sense.DisplayOrder,
            sense.Translations
                .Where(translation => translation.TargetLanguageId == targetLanguage.Id)
                .OrderBy(translation => translation.DisplayOrder)
                .ThenBy(translation => translation.TranslationText)
                .Select(translation => new SenseTranslationDto(
                    translation.Id,
                    targetLanguage.Code,
                    translation.TranslationText,
                    translation.NormalizedTranslationText,
                    translation.UsageNote,
                    translation.RegisterLabel,
                    translation.Confidence,
                    translation.DisplayOrder,
                    IsSaved: savedTranslationIds.Contains(translation.Id)))
                .ToArray(),
            sense.ExampleSentences
                .Where(example => example.TargetLanguageId is null || example.TargetLanguageId == targetLanguage.Id)
                .OrderBy(example => example.DisplayOrder)
                .Select(ToExampleSentenceDto)
                .ToArray(),
            word.Forms
                .Where(form => form.SenseId is null || form.SenseId == sense.Id)
                .OrderBy(form => form.DisplayOrder)
                .ThenBy(form => form.FormType)
                .Select(ToWordFormDto)
                .ToArray(),
            word.GrammarProfiles
                .Where(grammarProfile => grammarProfile.SenseId is null || grammarProfile.SenseId == sense.Id)
                .OrderBy(grammarProfile => grammarProfile.Article)
                .ThenBy(grammarProfile => grammarProfile.SourceProfileId)
                .Select(ToGrammarProfileDto)
                .ToArray(),
            word.Pronunciations
                .Where(pronunciation => pronunciation.SenseId is null || pronunciation.SenseId == sense.Id)
                .OrderBy(pronunciation => pronunciation.Text)
                .Select(ToPronunciationDto)
                .ToArray());
    }

    private static ExampleSentenceDto ToExampleSentenceDto(ExampleSentence exampleSentence)
    {
        return new ExampleSentenceDto(
            exampleSentence.Id,
            exampleSentence.SenseId,
            exampleSentence.SenseTranslationId,
            exampleSentence.SourceSentence,
            exampleSentence.NormalizedSourceSentence,
            exampleSentence.TranslatedSentence,
            exampleSentence.NormalizedTranslatedSentence,
            exampleSentence.DifficultyLevel,
            exampleSentence.Note,
            exampleSentence.DisplayOrder);
    }

    private static WordFormDto ToWordFormDto(WordForm form)
    {
        return new WordFormDto(
            form.Id,
            form.SenseId,
            form.FormType,
            form.FormText,
            form.NormalizedFormText,
            form.PartOfSpeechId,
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

    private static GrammarProfileDto ToGrammarProfileDto(WordGrammarProfile grammarProfile)
    {
        return new GrammarProfileDto(
            grammarProfile.Id,
            grammarProfile.SenseId,
            grammarProfile.PartOfSpeechId,
            grammarProfile.Article,
            grammarProfile.GrammaticalGender,
            grammarProfile.PluralForm,
            grammarProfile.AuxiliaryVerb,
            grammarProfile.IsIrregular,
            grammarProfile.IsReflexive,
            grammarProfile.IsSeparable,
            grammarProfile.Transitivity,
            grammarProfile.ConjugationClass,
            grammarProfile.Comparative,
            grammarProfile.Superlative,
            grammarProfile.Notes,
            grammarProfile.FeaturesJson);
    }

    private static PronunciationDto ToPronunciationDto(Pronunciation pronunciation)
    {
        return new PronunciationDto(
            pronunciation.Id,
            pronunciation.Text,
            pronunciation.NormalizedText,
            pronunciation.Ipa,
            pronunciation.Accent,
            pronunciation.Region,
            pronunciation.AudioUrl,
            pronunciation.AudioFormat);
    }

    private static string NormalizeLanguageCode(string code, string paramName)
    {
        return string.IsNullOrWhiteSpace(code)
            ? throw new ApplicationValidationException("Language code is required.")
            : code.Trim().ToLowerInvariant();
    }
}
