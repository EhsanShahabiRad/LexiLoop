using LexiLoop.Application.Collections;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfCollectionService(
    LexiLoopDbContext dbContext,
    ICurrentUserService currentUserService) : ICollectionService
{
    public async Task<CollectionDto> CreateCollectionAsync(
        CreateCollectionRequest request,
        CancellationToken cancellationToken = default)
    {
        var languagePair = await GetCurrentUserLanguagePairAsync(request.LanguagePairId, cancellationToken);
        await EnsureCollectionNameIsAvailableAsync(languagePair.Id, request.Name, null, cancellationToken);

        var collection = new Collection(
            languagePair,
            request.Name,
            color: request.Color,
            tags: request.Tags);

        dbContext.Collections.Add(collection);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToDto(collection);
    }

    public async Task<CollectionDto> RenameCollectionAsync(
        Guid collectionId,
        RenameCollectionRequest request,
        CancellationToken cancellationToken = default)
    {
        var collection = await GetCurrentUserCollectionAsync(collectionId, cancellationToken);

        if (collection.IsSystem)
        {
            throw new ApplicationValidationException("System collections cannot be renamed.");
        }

        await EnsureCollectionNameIsAvailableAsync(collection.LanguagePairId, request.Name, collection.Id, cancellationToken);

        collection.Rename(request.Name);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToDto(collection);
    }

    public async Task DeleteCollectionAsync(
        Guid collectionId,
        CancellationToken cancellationToken = default)
    {
        var collection = await GetCurrentUserCollectionAsync(collectionId, cancellationToken);

        if (collection.IsSystem)
        {
            throw new ApplicationValidationException("System collections cannot be deleted.");
        }

        var items = await dbContext.CollectionItems
            .Where(item => item.CollectionId == collection.Id)
            .ToListAsync(cancellationToken);

        dbContext.CollectionItems.RemoveRange(items);
        dbContext.Collections.Remove(collection);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CollectionDto>> GetCollectionsAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default)
    {
        await GetCurrentUserLanguagePairAsync(languagePairId, cancellationToken);

        var collections = await dbContext.Collections
            .AsNoTracking()
            .Include(collection => collection.CollectionTags)
            .Where(collection => collection.LanguagePairId == languagePairId)
            .OrderByDescending(collection => collection.IsSystem)
            .ThenBy(collection => collection.Name)
            .ToListAsync(cancellationToken);

        return collections.Select(ToDto).ToArray();
    }

    public async Task<CollectionItemDto> AddItemAsync(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken = default)
    {
        var collection = await GetCurrentUserCollectionAsync(collectionId, cancellationToken);
        var userMeaning = await GetCurrentUserMeaningAsync(userMeaningId, cancellationToken);

        if (collection.LanguagePairId != userMeaning.LanguagePairId)
        {
            throw new ApplicationValidationException("Collection and saved meaning must belong to the same language pair.");
        }

        var existingItem = await dbContext.CollectionItems
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.CollectionId == collectionId && item.UserMeaningId == userMeaningId,
                cancellationToken);

        if (existingItem is not null)
        {
            return await GetCollectionItemDtoAsync(existingItem.Id, cancellationToken);
        }

        var collectionItem = new CollectionItem(collection, userMeaning);
        dbContext.CollectionItems.Add(collectionItem);
        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetCollectionItemDtoAsync(collectionItem.Id, cancellationToken);
    }

    public async Task RemoveItemAsync(
        Guid collectionId,
        Guid userMeaningId,
        CancellationToken cancellationToken = default)
    {
        await GetCurrentUserCollectionAsync(collectionId, cancellationToken);

        var item = await (
                from collectionItem in dbContext.CollectionItems
                join collection in dbContext.Collections
                    on collectionItem.CollectionId equals collection.Id
                join languagePair in dbContext.UserLanguagePairs
                    on collection.LanguagePairId equals languagePair.Id
                where collectionItem.CollectionId == collectionId
                      && collectionItem.UserMeaningId == userMeaningId
                      && languagePair.UserId == currentUserService.UserId
                select collectionItem)
            .SingleOrDefaultAsync(cancellationToken);

        if (item is null)
        {
            return;
        }

        dbContext.CollectionItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CollectionItemDto>> GetItemsAsync(
        Guid collectionId,
        CancellationToken cancellationToken = default)
    {
        await GetCurrentUserCollectionAsync(collectionId, cancellationToken);

        return await CreateCollectionItemDtoQuery(
                collectionItem => collectionItem.CollectionId == collectionId,
                orderByAddedAt: true)
            .ToListAsync(cancellationToken);
    }

    private async Task<UserLanguagePair> GetCurrentUserLanguagePairAsync(
        Guid languagePairId,
        CancellationToken cancellationToken)
    {
        var languagePair = await dbContext.UserLanguagePairs.SingleOrDefaultAsync(
            existingLanguagePair =>
                existingLanguagePair.Id == languagePairId
                && existingLanguagePair.UserId == currentUserService.UserId,
            cancellationToken);

        return languagePair
            ?? throw new ApplicationValidationException("Language pair was not found for the current user.");
    }

    private async Task<Collection> GetCurrentUserCollectionAsync(
        Guid collectionId,
        CancellationToken cancellationToken)
    {
        var collection = await (
                from existingCollection in dbContext.Collections
                    .Include(collection => collection.CollectionTags)
                join languagePair in dbContext.UserLanguagePairs
                    on existingCollection.LanguagePairId equals languagePair.Id
                where existingCollection.Id == collectionId
                      && languagePair.UserId == currentUserService.UserId
                select existingCollection)
            .SingleOrDefaultAsync(cancellationToken);

        return collection
            ?? throw new ApplicationValidationException("Collection was not found for the current user.");
    }

    private async Task<UserMeaning> GetCurrentUserMeaningAsync(
        Guid userMeaningId,
        CancellationToken cancellationToken)
    {
        var userMeaning = await (
                from existingUserMeaning in dbContext.UserMeanings
                join languagePair in dbContext.UserLanguagePairs
                    on existingUserMeaning.LanguagePairId equals languagePair.Id
                where existingUserMeaning.Id == userMeaningId
                      && languagePair.UserId == currentUserService.UserId
                select existingUserMeaning)
            .SingleOrDefaultAsync(cancellationToken);

        return userMeaning
            ?? throw new ApplicationValidationException("Saved meaning was not found for the current user.");
    }

    private async Task EnsureCollectionNameIsAvailableAsync(
        Guid languagePairId,
        string name,
        Guid? collectionId,
        CancellationToken cancellationToken)
    {
        var normalizedName = Collection.Normalize(name);
        var exists = await dbContext.Collections.AnyAsync(
            collection =>
                collection.LanguagePairId == languagePairId
                && collection.Id != collectionId
                && collection.NormalizedName == normalizedName,
            cancellationToken);

        if (exists)
        {
            throw new ConflictException("A collection with this name already exists for the language pair.");
        }
    }

    private async Task<CollectionItemDto> GetCollectionItemDtoAsync(
        Guid collectionItemId,
        CancellationToken cancellationToken)
    {
        return await CreateCollectionItemDtoQuery(
                collectionItem => collectionItem.Id == collectionItemId)
            .SingleAsync(cancellationToken);
    }

    private IQueryable<CollectionItemDto> CreateCollectionItemDtoQuery(
        Expression<Func<CollectionItem, bool>> collectionItemFilter,
        bool orderByAddedAt = false)
    {
        var collectionItems = dbContext.CollectionItems.AsNoTracking().Where(collectionItemFilter);

        if (orderByAddedAt)
        {
            collectionItems = collectionItems.OrderBy(collectionItem => collectionItem.AddedAtUtc);
        }

        return from collectionItem in collectionItems
            join collection in dbContext.Collections.AsNoTracking()
                on collectionItem.CollectionId equals collection.Id
            join languagePair in dbContext.UserLanguagePairs.AsNoTracking()
                on collection.LanguagePairId equals languagePair.Id
            join userMeaning in dbContext.UserMeanings.AsNoTracking()
                on collectionItem.UserMeaningId equals userMeaning.Id
            join senseTranslation in dbContext.SenseTranslations.AsNoTracking()
                on userMeaning.SenseTranslationId equals senseTranslation.Id
            join wordSense in dbContext.WordSenses.AsNoTracking()
                on senseTranslation.SenseId equals wordSense.Id
            join wordLexeme in dbContext.WordLexemes.AsNoTracking()
                on wordSense.WordLexemeId equals wordLexeme.Id
            join word in dbContext.Words.AsNoTracking()
                on wordLexeme.WordId equals word.Id
            where languagePair.UserId == currentUserService.UserId
            select new CollectionItemDto(
                collectionItem.Id,
                collectionItem.CollectionId,
                collectionItem.UserMeaningId,
                userMeaning.SenseTranslationId,
                wordSense.Id,
                word.Id,
                word.Text,
                word.NormalizedText,
                senseTranslation.TranslationText,
                senseTranslation.NormalizedTranslationText,
                userMeaning.LearningStatus,
                collectionItem.AddedAtUtc);
    }

    private static CollectionDto ToDto(Collection collection)
    {
        return new CollectionDto(
            collection.Id,
            collection.LanguagePairId,
            collection.Name,
            collection.Kind,
            collection.Color,
            collection.IsSystem,
            collection.Tags.ToArray(),
            collection.CreatedAtUtc,
            collection.UpdatedAtUtc);
    }
}
