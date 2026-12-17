using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfUserVocabularyService(
    LexiLoopDbContext dbContext,
    ICurrentUserService currentUserService) : IUserVocabularyService
{
    public async Task<UserMeaningDto> SaveMeaningAsync(
        SaveUserMeaningRequest request,
        CancellationToken cancellationToken = default)
    {
        var languagePair = await GetCurrentUserLanguagePairAsync(request.LanguagePairId, cancellationToken);
        var translationContext = await GetSenseTranslationContextAsync(request.SenseTranslationId, cancellationToken);

        if (translationContext.Word.LanguageId != languagePair.SourceLanguageId
            || translationContext.SenseTranslation.TargetLanguageId != languagePair.TargetLanguageId)
        {
            throw new ApplicationValidationException("Sense translation does not match the selected language pair.");
        }

        await using var transaction = dbContext.Database.IsRelational() && dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
        if (dbContext.Database.IsNpgsql())
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({"lexiloop:user-vocabulary:" + languagePair.Id}, 0))", cancellationToken);

        Collection? collection;
        if (request.CollectionId.HasValue)
        {
            collection = await dbContext.Collections.SingleOrDefaultAsync(item => item.Id == request.CollectionId.Value
                && item.LanguagePairId == languagePair.Id, cancellationToken);
            if (collection is null)
                throw new ApplicationValidationException("Collection was not found for the selected language pair.");
        }
        else
        {
            collection = await dbContext.Collections.SingleOrDefaultAsync(item => item.LanguagePairId == languagePair.Id
                && item.IsSystem && item.Kind == CollectionKind.Leitner, cancellationToken);
            if (collection is null)
            {
                if (await dbContext.Collections.AnyAsync(item => item.LanguagePairId == languagePair.Id
                    && item.NormalizedName == Collection.Normalize("Leitner"), cancellationToken))
                    throw new ApplicationValidationException("The system Leitner collection is unavailable.");
                collection = Collection.CreateLeitner(languagePair);
                dbContext.Collections.Add(collection);
            }
        }

        var existing = await dbContext.UserMeanings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                userMeaning =>
                    userMeaning.LanguagePairId == request.LanguagePairId
                    && userMeaning.SenseTranslationId == request.SenseTranslationId,
                cancellationToken);

        var userMeaning = existing ?? new UserMeaning(
            languagePair,
            translationContext.SenseTranslation,
            translationContext.WordSense,
            translationContext.WordLexeme,
            translationContext.Word);

        if (existing is null) dbContext.UserMeanings.Add(userMeaning);
        if (!await dbContext.CollectionItems.AnyAsync(item => item.CollectionId == collection.Id
            && item.UserMeaningId == userMeaning.Id, cancellationToken))
            dbContext.CollectionItems.Add(new CollectionItem(collection, userMeaning));
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);

        return await GetUserMeaningDtoAsync(userMeaning.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<UserMeaningDto>> GetSavedMeaningsAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default)
    {
        await GetCurrentUserLanguagePairAsync(languagePairId, cancellationToken);

        return await CreateUserMeaningDtoQuery(
                userMeaning => userMeaning.LanguagePairId == languagePairId,
                orderByAddedAt: true)
            .ToListAsync(cancellationToken);
    }

    public async Task RemoveMeaningAsync(
        Guid userMeaningId,
        CancellationToken cancellationToken = default)
    {
        var userId = currentUserService.UserId;

        var userMeaning = await (
                from savedMeaning in dbContext.UserMeanings
                join languagePair in dbContext.UserLanguagePairs
                    on savedMeaning.LanguagePairId equals languagePair.Id
                where savedMeaning.Id == userMeaningId
                      && languagePair.UserId == userId
                select savedMeaning)
            .SingleOrDefaultAsync(cancellationToken);

        if (userMeaning is null)
        {
            throw new ApplicationValidationException("Saved meaning was not found for the current user.");
        }

        dbContext.UserMeanings.Remove(userMeaning);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<UserLanguagePair> GetCurrentUserLanguagePairAsync(
        Guid languagePairId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId;

        var languagePair = await dbContext.UserLanguagePairs.SingleOrDefaultAsync(
            existingLanguagePair =>
                existingLanguagePair.Id == languagePairId
                && existingLanguagePair.UserId == userId,
            cancellationToken);

        return languagePair
            ?? throw new ApplicationValidationException("Language pair was not found for the current user.");
    }

    private async Task<SenseTranslationContext> GetSenseTranslationContextAsync(
        Guid senseTranslationId,
        CancellationToken cancellationToken)
    {
        var context = await (
                from senseTranslation in dbContext.SenseTranslations
                join wordSense in dbContext.WordSenses
                    on senseTranslation.SenseId equals wordSense.Id
                join wordLexeme in dbContext.WordLexemes
                    on wordSense.WordLexemeId equals wordLexeme.Id
                join word in dbContext.Words
                    on wordLexeme.WordId equals word.Id
                where senseTranslation.Id == senseTranslationId
                select new SenseTranslationContext(senseTranslation, wordSense, wordLexeme, word))
            .SingleOrDefaultAsync(cancellationToken);

        return context
            ?? throw new ApplicationValidationException("Sense translation was not found.");
    }

    private async Task<UserMeaningDto> GetUserMeaningDtoAsync(
        Guid userMeaningId,
        CancellationToken cancellationToken)
    {
        var userMeaning = await CreateUserMeaningDtoQuery(
                userMeaning => userMeaning.Id == userMeaningId)
            .SingleAsync(cancellationToken);

        return userMeaning;
    }

    private IQueryable<UserMeaningDto> CreateUserMeaningDtoQuery(
        Expression<Func<UserMeaning, bool>> userMeaningFilter,
        bool orderByAddedAt = false)
    {
        var userId = currentUserService.UserId;
        var userMeanings = dbContext.UserMeanings.AsNoTracking().Where(userMeaningFilter);

        if (orderByAddedAt)
        {
            userMeanings = userMeanings.OrderBy(userMeaning => userMeaning.AddedAtUtc);
        }

        return from userMeaning in userMeanings
            join languagePair in dbContext.UserLanguagePairs.AsNoTracking()
                on userMeaning.LanguagePairId equals languagePair.Id
            join senseTranslation in dbContext.SenseTranslations.AsNoTracking()
                on userMeaning.SenseTranslationId equals senseTranslation.Id
            join wordSense in dbContext.WordSenses.AsNoTracking()
                on senseTranslation.SenseId equals wordSense.Id
            join wordLexeme in dbContext.WordLexemes.AsNoTracking()
                on wordSense.WordLexemeId equals wordLexeme.Id
            join word in dbContext.Words.AsNoTracking()
                on wordLexeme.WordId equals word.Id
            join sourceLanguage in dbContext.Languages.AsNoTracking()
                on languagePair.SourceLanguageId equals sourceLanguage.Id
            join targetLanguage in dbContext.Languages.AsNoTracking()
                on languagePair.TargetLanguageId equals targetLanguage.Id
            join partOfSpeech in dbContext.PartsOfSpeech.AsNoTracking()
                on wordLexeme.PartOfSpeechId equals partOfSpeech.Id into partOfSpeechJoin
            from partOfSpeech in partOfSpeechJoin.DefaultIfEmpty()
            where languagePair.UserId == userId
            select new UserMeaningDto(
                userMeaning.Id,
                userMeaning.LanguagePairId,
                userMeaning.SenseTranslationId,
                wordSense.Id,
                word.Id,
                word.Text,
                word.NormalizedText,
                senseTranslation.TranslationText,
                senseTranslation.NormalizedTranslationText,
                sourceLanguage.Code,
                targetLanguage.Code,
                wordLexeme.PartOfSpeechId,
                partOfSpeech == null ? null : partOfSpeech.Code,
                partOfSpeech == null ? null : partOfSpeech.Name,
                userMeaning.LearningStatus,
                userMeaning.ReviewCount,
                userMeaning.CorrectCount,
                userMeaning.IncorrectCount,
                userMeaning.LastReviewedAtUtc,
                userMeaning.NextReviewAtUtc,
                userMeaning.AddedAtUtc,
                userMeaning.UpdatedAtUtc);
    }

    private sealed record SenseTranslationContext(
        SenseTranslation SenseTranslation,
        WordSense WordSense,
        WordLexeme WordLexeme,
        Word Word);
}
