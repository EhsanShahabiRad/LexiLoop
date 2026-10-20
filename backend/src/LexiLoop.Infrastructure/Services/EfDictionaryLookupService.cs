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

        var word = await GetWordGraphAsync(sourceLanguage.Id, identityText, searchText, cancellationToken);

        if (word is null)
        {
            return new DictionaryLookupResultDto(null, sourceLanguage.Code, targetLanguage.Code, true, false, []);
        }

        var savedTranslationIds = languagePair is null
            ? new HashSet<Guid>()
            : await GetSavedTranslationIdsAsync(languagePair.Id, cancellationToken);

        return await ToLookupResultAsync(word, sourceLanguage, targetLanguage, savedTranslationIds, cancellationToken);
    }

    private async Task<Language> GetLanguageAsync(string code, CancellationToken cancellationToken)
    {
        var language = await dbContext.Languages
            .AsNoTracking()
            .SingleOrDefaultAsync(existing => existing.Code == code && existing.IsActive, cancellationToken);

        return language ?? throw new ApplicationValidationException($"Language '{code}' is not supported.");
    }

    private async Task<Word?> GetWordGraphAsync(
        Guid sourceLanguageId,
        string identityText,
        string searchText,
        CancellationToken cancellationToken)
    {
        return await dbContext.Words
            .Include(word => word.Lexemes)
                .ThenInclude(lexeme => lexeme.Senses)
                    .ThenInclude(sense => sense.Translations)
            .Include(word => word.Lexemes)
                .ThenInclude(lexeme => lexeme.ExampleSentences)
            .Include(word => word.Lexemes)
                .ThenInclude(lexeme => lexeme.Forms)
            .Include(word => word.Lexemes)
                .ThenInclude(lexeme => lexeme.GrammarProfiles)
            .Include(word => word.Lexemes)
                .ThenInclude(lexeme => lexeme.Pronunciations)
            .AsNoTracking()
            .Where(word => word.LanguageId == sourceLanguageId && word.SearchText == searchText)
            .OrderByDescending(word => word.NormalizedText == identityText)
            .ThenBy(word => word.Text)
            .FirstOrDefaultAsync(cancellationToken);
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
        Word word,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlySet<Guid> savedTranslationIds,
        CancellationToken cancellationToken)
    {
        var partOfSpeechIds = word.Lexemes
            .Where(lexeme => lexeme.PartOfSpeechId.HasValue)
            .Select(lexeme => lexeme.PartOfSpeechId!.Value)
            .Distinct()
            .ToArray();

        var partOfSpeechById = await dbContext.PartsOfSpeech
            .AsNoTracking()
            .Where(partOfSpeech => partOfSpeechIds.Contains(partOfSpeech.Id))
            .ToDictionaryAsync(partOfSpeech => partOfSpeech.Id, cancellationToken);

        var orderedLexemes = word.Lexemes
            .OrderBy(lexeme => lexeme.DisplayOrder)
            .ThenBy(lexeme => lexeme.LexemeKey)
            .ToArray();

        var senses = orderedLexemes
            .SelectMany(lexeme => lexeme.Senses
                .OrderBy(sense => sense.DisplayOrder)
                .ThenBy(sense => sense.DefinitionText)
                .Select(sense => ToWordSenseDto(lexeme, sense, targetLanguage, savedTranslationIds, partOfSpeechById)))
            .ToArray();

        var entryKind = orderedLexemes.FirstOrDefault()?.EntryKind ?? LexicalEntryKind.Word;

        return new DictionaryLookupResultDto(
            new DictionaryWordDto(word.Id, word.Text, word.NormalizedText, sourceLanguage.Code, entryKind.ToString()),
            sourceLanguage.Code,
            targetLanguage.Code,
            true,
            true,
            senses);
    }

    private static WordSenseDto ToWordSenseDto(
        WordLexeme lexeme,
        WordSense sense,
        Language targetLanguage,
        IReadOnlySet<Guid> savedTranslationIds,
        IReadOnlyDictionary<Guid, PartOfSpeech> partOfSpeechById)
    {
        PartOfSpeech? partOfSpeech = null;
        if (lexeme.PartOfSpeechId.HasValue)
        {
            partOfSpeechById.TryGetValue(lexeme.PartOfSpeechId.Value, out partOfSpeech);
        }

        return new WordSenseDto(
            sense.Id,
            lexeme.PartOfSpeechId,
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
                    translation.DisplayOrder,
                    savedTranslationIds.Contains(translation.Id)))
                .ToArray(),
            lexeme.ExampleSentences
                .Where(example => (example.SenseId is null || example.SenseId == sense.Id)
                    && (example.TargetLanguageId is null || example.TargetLanguageId == targetLanguage.Id))
                .OrderBy(example => example.DisplayOrder)
                .Select(ToExampleSentenceDto)
                .ToArray(),
            lexeme.Forms
                .OrderBy(form => form.DisplayOrder)
                .ThenBy(form => form.FormType)
                .Select(form => ToWordFormDto(form, lexeme.PartOfSpeechId))
                .ToArray(),
            lexeme.GrammarProfiles
                .OrderBy(profile => profile.ProfileType)
                .ThenBy(profile => profile.Id)
                .Select(profile => ToGrammarProfileDto(profile, lexeme.PartOfSpeechId))
                .ToArray(),
            lexeme.Pronunciations
                .OrderBy(pronunciation => pronunciation.Text)
                .Select(ToPronunciationDto)
                .ToArray());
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

    private static WordFormDto ToWordFormDto(WordForm form, Guid? partOfSpeechId)
    {
        return new WordFormDto(
            form.Id,
            null,
            form.FormType,
            form.FormText,
            form.NormalizedFormText,
            partOfSpeechId,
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

    private static GrammarProfileDto ToGrammarProfileDto(WordGrammarProfile profile, Guid? partOfSpeechId)
    {
        return new GrammarProfileDto(
            profile.Id,
            null,
            partOfSpeechId,
            profile.Article,
            profile.GrammaticalGender,
            null,
            profile.PrimaryAuxiliaryVerb,
            profile.IsIrregular,
            profile.IsReflexive,
            profile.IsSeparable,
            profile.Transitivity,
            profile.ConjugationClass,
            null,
            null,
            profile.Notes,
            profile.FeaturesJson);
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

    private static string NormalizeLanguageCode(string code)
    {
        return string.IsNullOrWhiteSpace(code)
            ? throw new ApplicationValidationException("Language code is required.")
            : code.Trim().ToLowerInvariant();
    }
}
