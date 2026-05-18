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
                    languagePair.CreatedAtUtc))
            .ToListAsync(cancellationToken);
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

        await EnsureCurrentUserExistsAsync(userId, cancellationToken);

        var languagePair = new UserLanguagePair(userId, request.SourceLanguageId, request.TargetLanguageId);
        var leitnerCollection = Collection.CreateLeitner(languagePair);

        dbContext.UserLanguagePairs.Add(languagePair);
        dbContext.Collections.Add(leitnerCollection);

        await dbContext.SaveChangesAsync(cancellationToken);

        return new UserLanguagePairDto(
            languagePair.Id,
            ToLanguageDto(sourceLanguage),
            ToLanguageDto(targetLanguage),
            languagePair.CreatedAtUtc);
    }

    private async Task EnsureCurrentUserExistsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.Users.AnyAsync(user => user.Id == userId, cancellationToken);

        if (exists)
        {
            return;
        }

        var user = new User(
            firebaseUid: "dev-user",
            email: "dev-user@lexiloop.local",
            displayName: "Development User");

        dbContext.Users.Add(user);
        dbContext.Entry(user).Property(entity => entity.Id).CurrentValue = userId;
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
