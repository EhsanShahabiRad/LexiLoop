using LexiLoop.Application.Collections;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class CollectionServiceTests
{
    private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task CreateCollection_CreatesCustomCollectionWithOptionalTags()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);

        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel", "#336699", ["A1", "verbs"]));

        Assert.Equal(context.LanguagePair.Id, collection.LanguagePairId);
        Assert.Equal("Travel", collection.Name);
        Assert.Equal(CollectionKind.Custom, collection.Kind);
        Assert.False(collection.IsSystem);
        Assert.Equal(["A1", "verbs"], collection.Tags);
    }

    [Fact]
    public async Task RenameCollection_RenamesCustomCollection()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));

        var renamed = await service.RenameCollectionAsync(
            collection.Id,
            new RenameCollectionRequest("Work"));

        Assert.Equal("Work", renamed.Name);
    }

    [Fact]
    public async Task CreateCollection_RejectsDuplicateNormalizedName()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);

        await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));

        await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateCollectionAsync(
                new CreateCollectionRequest(context.LanguagePair.Id, "  travel  ")));
    }

    [Fact]
    public async Task CreateCollection_NormalizesDuplicateTags()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);

        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel", Tags: ["A1", " a1 ", "Verbs"]));

        Assert.Equal(["A1", "Verbs"], collection.Tags);

        var persisted = await dbContext.Collections
            .Include(existingCollection => existingCollection.CollectionTags)
            .SingleAsync(existingCollection => existingCollection.Id == collection.Id);

        Assert.Equal(2, persisted.CollectionTags.Count);
    }

    [Fact]
    public async Task DeleteCollection_DeletesCustomCollection()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));

        await service.DeleteCollectionAsync(collection.Id);

        Assert.False(await dbContext.Collections.AnyAsync(existing => existing.Id == collection.Id));
    }

    [Fact]
    public async Task SystemCollections_CannotBeRenamedOrDeleted()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ApplicationValidationException>(
            () => service.RenameCollectionAsync(context.LeitnerCollection.Id, new RenameCollectionRequest("New name")));
        await Assert.ThrowsAsync<ApplicationValidationException>(
            () => service.DeleteCollectionAsync(context.LeitnerCollection.Id));

        Assert.True(await dbContext.Collections.AnyAsync(existing => existing.Id == context.LeitnerCollection.Id));
    }

    [Fact]
    public async Task AddAndRemoveCollectionItem_ManagesMembershipOnly()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));

        var item = await service.AddItemAsync(collection.Id, context.UserMeaning.Id);
        var items = await service.GetItemsAsync(collection.Id);

        Assert.Single(items);
        Assert.Equal(context.UserMeaning.Id, item.UserMeaningId);
        Assert.Equal("house", item.WordText);

        await service.RemoveItemAsync(collection.Id, context.UserMeaning.Id);

        Assert.Empty(await service.GetItemsAsync(collection.Id));
        Assert.True(await dbContext.UserMeanings.AnyAsync(existing => existing.Id == context.UserMeaning.Id));
    }

    [Fact]
    public async Task AddingSameUserMeaningTwice_DoesNotCreateDuplicate()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));

        var first = await service.AddItemAsync(collection.Id, context.UserMeaning.Id);
        var second = await service.AddItemAsync(collection.Id, context.UserMeaning.Id);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await dbContext.CollectionItems.CountAsync());
    }

    [Fact]
    public async Task AddItem_RejectsLanguagePairMismatch()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var mismatchedCollection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.SecondLanguagePair.Id, "German to English"));

        await Assert.ThrowsAsync<ApplicationValidationException>(
            () => service.AddItemAsync(mismatchedCollection.Id, context.UserMeaning.Id));

        Assert.Equal(0, await dbContext.CollectionItems.CountAsync());
    }

    [Fact]
    public async Task DeletingCollection_DoesNotDeleteUserMeaningOrSharedDictionaryData()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedContextAsync(dbContext);
        var service = CreateService(dbContext);
        var collection = await service.CreateCollectionAsync(
            new CreateCollectionRequest(context.LanguagePair.Id, "Travel"));
        await service.AddItemAsync(collection.Id, context.UserMeaning.Id);

        await service.DeleteCollectionAsync(collection.Id);

        Assert.True(await dbContext.UserMeanings.AnyAsync(existing => existing.Id == context.UserMeaning.Id));
        Assert.True(await dbContext.Words.AnyAsync(existing => existing.Id == context.Word.Id));
        Assert.True(await dbContext.SenseTranslations.AnyAsync(existing => existing.Id == context.SenseTranslation.Id));
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static EfCollectionService CreateService(LexiLoopDbContext dbContext)
    {
        return new EfCollectionService(dbContext, new TestCurrentUserService(UserId));
    }

    private static async Task<CollectionContext> SeedContextAsync(LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var noun = new PartOfSpeech("Noun", "noun", 1);
        var languagePair = new UserLanguagePair(UserId, english.Id, german.Id);
        var secondLanguagePair = new UserLanguagePair(UserId, german.Id, english.Id);
        var leitnerCollection = Collection.CreateLeitner(languagePair);
        var word = new Word("house", english.Id);
        var wordSense = new WordSense(word, noun.Id);
        var senseTranslation = new SenseTranslation(wordSense, german.Id, "Haus");
        var userMeaning = new UserMeaning(languagePair, senseTranslation, wordSense, word);

        dbContext.Languages.AddRange(english, german);
        dbContext.PartsOfSpeech.Add(noun);
        dbContext.UserLanguagePairs.AddRange(languagePair, secondLanguagePair);
        dbContext.Collections.Add(leitnerCollection);
        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(wordSense);
        dbContext.SenseTranslations.Add(senseTranslation);
        dbContext.UserMeanings.Add(userMeaning);
        await dbContext.SaveChangesAsync();

        return new CollectionContext(
            languagePair,
            secondLanguagePair,
            leitnerCollection,
            word,
            senseTranslation,
            userMeaning);
    }

    private sealed record CollectionContext(
        UserLanguagePair LanguagePair,
        UserLanguagePair SecondLanguagePair,
        Collection LeitnerCollection,
        Word Word,
        SenseTranslation SenseTranslation,
        UserMeaning UserMeaning);

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
