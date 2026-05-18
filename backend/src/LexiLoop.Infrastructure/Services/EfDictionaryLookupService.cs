using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfDictionaryLookupService(
    LexiLoopDbContext dbContext,
    ITranslationProvider translationProvider) : IDictionaryLookupService
{
    private const string UnknownPartOfSpeechCode = "unknown";

    public async Task<DictionaryLookupResultDto> LookupAsync(
        DictionaryLookupRequest request,
        CancellationToken cancellationToken = default)
    {
        var sourceLanguageCode = NormalizeLanguageCode(request.SourceLanguage, nameof(request.SourceLanguage));
        var targetLanguageCode = NormalizeLanguageCode(request.TargetLanguage, nameof(request.TargetLanguage));
        var text = Word.Normalize(request.Text);

        if (sourceLanguageCode == targetLanguageCode)
        {
            throw new ApplicationValidationException("Source and target languages must be different.");
        }

        var sourceLanguage = await GetLanguageAsync(sourceLanguageCode, nameof(request.SourceLanguage), cancellationToken);
        var targetLanguage = await GetLanguageAsync(targetLanguageCode, nameof(request.TargetLanguage), cancellationToken);

        var word = await dbContext.Words
            .Include(existingWord => existingWord.Forms)
            .Include(existingWord => existingWord.GrammarProfile)
            .SingleOrDefaultAsync(
                existingWord =>
                    existingWord.LanguageId == sourceLanguage.Id
                    && existingWord.NormalizedText == text,
                cancellationToken);

        if (word is not null)
        {
            var cachedMeanings = await GetMeaningsAsync(word.Id, targetLanguage.Id, cancellationToken);

            if (cachedMeanings.Count > 0)
            {
                return ToLookupResult(word, sourceLanguage, targetLanguage, cachedMeanings, isCached: true);
            }
        }

        word ??= new Word(request.Text, sourceLanguage.Id);

        var translation = await translationProvider.TranslateAsync(
            new TranslationRequest(sourceLanguage.Code, targetLanguage.Code, word.Text),
            cancellationToken);

        var normalizedMeaning = Meaning.Normalize(translation.TranslatedText);
        var existingMeaning = await dbContext.Meanings
            .Include(meaning => meaning.ExampleSentences)
            .SingleOrDefaultAsync(
                meaning =>
                    meaning.WordId == word.Id
                    && meaning.TargetLanguageId == targetLanguage.Id
                    && meaning.NormalizedMeaning == normalizedMeaning,
                cancellationToken);

        if (existingMeaning is not null)
        {
            return ToLookupResult(
                word,
                sourceLanguage,
                targetLanguage,
                [existingMeaning],
                isCached: true);
        }

        var partOfSpeech = await dbContext.PartsOfSpeech.SingleOrDefaultAsync(
            existingPartOfSpeech => existingPartOfSpeech.Code == UnknownPartOfSpeechCode,
            cancellationToken);

        if (partOfSpeech is null)
        {
            throw new InvalidOperationException("The unknown part of speech seed data is missing.");
        }

        var meaning = new Meaning(
            word,
            partOfSpeech.Id,
            translation.TranslatedText,
            targetLanguage.Id,
            sourceProvider: translation.Provider,
            providerReference: translation.ProviderReference);

        if (dbContext.Entry(word).State == EntityState.Detached)
        {
            dbContext.Words.Add(word);
        }

        dbContext.Meanings.Add(meaning);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToLookupResult(
            word,
            sourceLanguage,
            targetLanguage,
            [meaning],
            isCached: false);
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

    private async Task<List<MeaningProjection>> GetMeaningsAsync(
        Guid wordId,
        Guid targetLanguageId,
        CancellationToken cancellationToken)
    {
        return await (
                from meaning in dbContext.Meanings
                    .AsNoTracking()
                    .Include(existingMeaning => existingMeaning.ExampleSentences)
                join partOfSpeech in dbContext.PartsOfSpeech.AsNoTracking()
                    on meaning.PartOfSpeechId equals partOfSpeech.Id
                where meaning.WordId == wordId
                      && meaning.TargetLanguageId == targetLanguageId
                orderby partOfSpeech.SortOrder, meaning.MeaningText
                select new MeaningProjection(meaning, partOfSpeech))
            .ToListAsync(cancellationToken);
    }

    private static DictionaryLookupResultDto ToLookupResult(
        Word word,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<Meaning> meanings,
        bool isCached)
    {
        var meaningDtos = meanings
            .Select(meaning => new MeaningDto(
                meaning.Id,
                meaning.MeaningText,
                meaning.NormalizedMeaning,
                meaning.PartOfSpeechId,
                UnknownPartOfSpeechCode,
                "Unknown",
                meaning.UsageNote,
                meaning.SourceProvider,
                meaning.ProviderReference,
                ToExampleSentenceDtos(meaning.ExampleSentences)))
            .ToArray();

        return ToLookupResult(word, sourceLanguage, targetLanguage, meaningDtos, isCached);
    }

    private static DictionaryLookupResultDto ToLookupResult(
        Word word,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<MeaningProjection> meanings,
        bool isCached)
    {
        var meaningDtos = meanings
            .Select(projection => new MeaningDto(
                projection.Meaning.Id,
                projection.Meaning.MeaningText,
                projection.Meaning.NormalizedMeaning,
                projection.PartOfSpeech.Id,
                projection.PartOfSpeech.Code,
                projection.PartOfSpeech.Name,
                projection.Meaning.UsageNote,
                projection.Meaning.SourceProvider,
                projection.Meaning.ProviderReference,
                ToExampleSentenceDtos(projection.Meaning.ExampleSentences)))
            .ToArray();

        return ToLookupResult(word, sourceLanguage, targetLanguage, meaningDtos, isCached);
    }

    private static DictionaryLookupResultDto ToLookupResult(
        Word word,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyList<MeaningDto> meanings,
        bool isCached)
    {
        return new DictionaryLookupResultDto(
            word.Id,
            word.Text,
            word.NormalizedText,
            sourceLanguage.Code,
            targetLanguage.Code,
            isCached,
            meanings,
            word.Forms
                .OrderBy(form => form.SortOrder)
                .ThenBy(form => form.FormType)
                .Select(ToWordFormDto)
                .ToArray(),
            word.GrammarProfile is null ? null : ToGrammarProfileDto(word.GrammarProfile));
    }

    private static IReadOnlyList<ExampleSentenceDto> ToExampleSentenceDtos(
        IEnumerable<ExampleSentence> exampleSentences)
    {
        return exampleSentences
            .OrderBy(exampleSentence => exampleSentence.SortOrder)
            .Select(exampleSentence => new ExampleSentenceDto(
                exampleSentence.Id,
                exampleSentence.SourceSentence,
                exampleSentence.TranslatedSentence,
                exampleSentence.DifficultyLevel,
                exampleSentence.Note,
                exampleSentence.SourceProvider,
                exampleSentence.ProviderReference,
                exampleSentence.SortOrder))
            .ToArray();
    }

    private static WordFormDto ToWordFormDto(WordForm form)
    {
        return new WordFormDto(
            form.Id,
            form.FormType,
            form.FormText,
            form.NormalizedForm,
            form.PartOfSpeechId,
            form.Tense,
            form.Mood,
            form.GrammaticalPerson,
            form.GrammaticalNumber,
            form.GrammaticalCase,
            form.Gender,
            form.Note,
            form.SortOrder);
    }

    private static GrammarProfileDto ToGrammarProfileDto(WordGrammarProfile grammarProfile)
    {
        return new GrammarProfileDto(
            grammarProfile.Id,
            grammarProfile.PartOfSpeechId,
            grammarProfile.Article,
            grammarProfile.Gender,
            grammarProfile.PluralForm,
            grammarProfile.AuxiliaryVerb,
            grammarProfile.ComparativeForm,
            grammarProfile.SuperlativeForm,
            grammarProfile.IsIrregular,
            grammarProfile.GrammarNote);
    }

    private static string NormalizeLanguageCode(string code, string paramName)
    {
        return string.IsNullOrWhiteSpace(code)
            ? throw new ApplicationValidationException("Language code is required.")
            : code.Trim().ToLowerInvariant();
    }

    private sealed record MeaningProjection(Meaning Meaning, PartOfSpeech PartOfSpeech);
}
