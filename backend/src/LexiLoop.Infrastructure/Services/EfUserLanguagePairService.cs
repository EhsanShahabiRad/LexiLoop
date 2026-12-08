using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Languages;
using LexiLoop.Application.UserLanguagePairs;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfUserLanguagePairService(
    LexiLoopDbContext dbContext,
    ICurrentUserService currentUserService) : IUserLanguagePairService
{
    public async Task<IReadOnlyList<UserLanguagePairDto>> GetLanguagePairsAsync(CancellationToken cancellationToken = default)
    {
        var userId = currentUserService.UserId;

        return await (
                from languagePair in dbContext.UserLanguagePairs.AsNoTracking()
                join user in dbContext.Users.AsNoTracking()
                    on languagePair.UserId equals user.Id
                join sourceLanguage in dbContext.Languages.AsNoTracking()
                    on languagePair.SourceLanguageId equals sourceLanguage.Id
                join targetLanguage in dbContext.Languages.AsNoTracking()
                    on languagePair.TargetLanguageId equals targetLanguage.Id
                where languagePair.UserId == userId
                orderby sourceLanguage.Name, targetLanguage.Name
                select new UserLanguagePairDto(
                    languagePair.Id,
                    new LanguageDto(
                        sourceLanguage.Id,
                        sourceLanguage.Code,
                        sourceLanguage.Name,
                        sourceLanguage.NativeName,
                        sourceLanguage.SortOrder),
                    new LanguageDto(
                        targetLanguage.Id,
                        targetLanguage.Code,
                        targetLanguage.Name,
                        targetLanguage.NativeName,
                        targetLanguage.SortOrder),
                    languagePair.CreatedAtUtc)
                {
                    IsPreferred = user.PreferredSourceLanguageId == languagePair.SourceLanguageId
                        && user.PreferredTargetLanguageId == languagePair.TargetLanguageId
                })
            .ToListAsync(cancellationToken);
    }

    public async Task<UserLanguagePairDto?> SetPreferredLanguagePairAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default)
    {
        var userId = currentUserService.UserId;
        var selected = await (
            from pair in dbContext.UserLanguagePairs.AsNoTracking()
            join source in dbContext.Languages.AsNoTracking() on pair.SourceLanguageId equals source.Id
            join target in dbContext.Languages.AsNoTracking() on pair.TargetLanguageId equals target.Id
            where pair.Id == languagePairId && pair.UserId == userId
            select new { Pair = pair, Source = source, Target = target })
            .SingleOrDefaultAsync(cancellationToken);
        if (selected is null) return null;
        if (!selected.Source.IsActive || !selected.Target.IsActive)
            throw new ApplicationValidationException("Source and target languages must both exist and be active.");

        var user = await GetCurrentUserAsync(userId, cancellationToken);
        SetPreferredPair(user, selected.Source.Id, selected.Target.Id);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new(selected.Pair.Id, ToLanguageDto(selected.Source), ToLanguageDto(selected.Target), selected.Pair.CreatedAtUtc)
        { IsPreferred = true };
    }

    public async Task<UserLanguagePairDto> CreateLanguagePairAsync(
        CreateUserLanguagePairRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.SourceLanguageId == request.TargetLanguageId)
        {
            throw new ApplicationValidationException("Source and target languages must be different.");
        }

        var sourceLanguage = await dbContext.Languages
            .SingleOrDefaultAsync(
                language => language.Id == request.SourceLanguageId && language.IsActive,
                cancellationToken);
        var targetLanguage = await dbContext.Languages
            .SingleOrDefaultAsync(
                language => language.Id == request.TargetLanguageId && language.IsActive,
                cancellationToken);

        if (sourceLanguage is null || targetLanguage is null)
        {
            throw new ApplicationValidationException("Source and target languages must both exist and be active.");
        }

        var userId = currentUserService.UserId;

        var alreadyExists = await dbContext.UserLanguagePairs.AnyAsync(
            languagePair =>
                languagePair.UserId == userId
                && languagePair.SourceLanguageId == request.SourceLanguageId
                && languagePair.TargetLanguageId == request.TargetLanguageId,
            cancellationToken);

        if (alreadyExists)
        {
            throw new ConflictException("The language pair already exists for the current user.");
        }

        var user = await GetCurrentUserAsync(userId, cancellationToken);

        var languagePair = new UserLanguagePair(userId, request.SourceLanguageId, request.TargetLanguageId);
        var leitnerCollection = Collection.CreateLeitner(languagePair);

        dbContext.UserLanguagePairs.Add(languagePair);
        dbContext.Collections.Add(leitnerCollection);
        SetPreferredPair(user, request.SourceLanguageId, request.TargetLanguageId);

        await dbContext.SaveChangesAsync(cancellationToken);

        return new UserLanguagePairDto(
            languagePair.Id,
            ToLanguageDto(sourceLanguage),
            ToLanguageDto(targetLanguage),
            languagePair.CreatedAtUtc) { IsPreferred = true };
    }

    private void SetPreferredPair(User user, Guid sourceLanguageId, Guid targetLanguageId)
    {
        user.SetPreferredLanguagePair(sourceLanguageId, targetLanguageId);
        // Both directed values must be written together, including from a stale tracked user.
        dbContext.Entry(user).Property(value => value.PreferredSourceLanguageId).IsModified = true;
        dbContext.Entry(user).Property(value => value.PreferredTargetLanguageId).IsModified = true;
    }

    private async Task<User> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
            ?? throw new ApplicationValidationException("An authenticated local user is required.");
    }

    private static LanguageDto ToLanguageDto(Language language)
    {
        return new LanguageDto(
            language.Id,
            language.Code,
            language.Name,
            language.NativeName,
            language.SortOrder);
    }
}
