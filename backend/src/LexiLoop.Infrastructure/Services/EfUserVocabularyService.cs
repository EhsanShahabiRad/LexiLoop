using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Dictionary;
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
        var meaningContext = await GetMeaningContextAsync(request.MeaningId, cancellationToken);

        if (meaningContext.Word.LanguageId != languagePair.SourceLanguageId
            || meaningContext.Meaning.TargetLanguageId != languagePair.TargetLanguageId)
        {
            throw new ApplicationValidationException("Meaning does not match the selected language pair.");
        }

        var existing = await dbContext.UserMeanings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                userMeaning =>
                    userMeaning.LanguagePairId == request.LanguagePairId
                    && userMeaning.MeaningId == request.MeaningId,
                cancellationToken);

        if (existing is not null)
        {
            return await GetUserMeaningDtoAsync(existing.Id, cancellationToken);
        }

        var userMeaning = new UserMeaning(
            languagePair,
            meaningContext.Meaning,
            meaningContext.Word.LanguageId);

        dbContext.UserMeanings.Add(userMeaning);
        await dbContext.SaveChangesAsync(cancellationToken);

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

    private async Task<MeaningContext> GetMeaningContextAsync(
        Guid meaningId,
        CancellationToken cancellationToken)
    {
        var meaningContext = await (
                from meaning in dbContext.Meanings
                join word in dbContext.Words
                    on meaning.WordId equals word.Id
                where meaning.Id == meaningId
                select new MeaningContext(meaning, word))
            .SingleOrDefaultAsync(cancellationToken);

        return meaningContext
            ?? throw new ApplicationValidationException("Meaning was not found.");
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
            join meaning in dbContext.Meanings.AsNoTracking()
                on userMeaning.MeaningId equals meaning.Id
            join word in dbContext.Words.AsNoTracking()
                on meaning.WordId equals word.Id
            join sourceLanguage in dbContext.Languages.AsNoTracking()
                on languagePair.SourceLanguageId equals sourceLanguage.Id
            join targetLanguage in dbContext.Languages.AsNoTracking()
                on languagePair.TargetLanguageId equals targetLanguage.Id
            join partOfSpeech in dbContext.PartsOfSpeech.AsNoTracking()
                on meaning.PartOfSpeechId equals partOfSpeech.Id
            where languagePair.UserId == userId
            select new UserMeaningDto(
                userMeaning.Id,
                userMeaning.LanguagePairId,
                userMeaning.MeaningId,
                word.Id,
                word.Text,
                word.NormalizedText,
                meaning.MeaningText,
                meaning.NormalizedMeaning,
                sourceLanguage.Code,
                targetLanguage.Code,
                partOfSpeech.Id,
                partOfSpeech.Code,
                partOfSpeech.Name,
                userMeaning.LearningStatus,
                userMeaning.ReviewCount,
                userMeaning.CorrectCount,
                userMeaning.IncorrectCount,
                userMeaning.LastReviewedAtUtc,
                userMeaning.NextReviewAtUtc,
                userMeaning.AddedAtUtc,
                userMeaning.UpdatedAtUtc);
    }

    private sealed record MeaningContext(Meaning Meaning, Word Word);
}
