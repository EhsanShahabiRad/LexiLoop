using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class UserVocabularyServiceTests
{
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task SaveMeaning_CreatesUserMeaningWithLearningState()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);

        var saved = await service.SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseMeaning.Id));

        Assert.Equal(context.LanguagePair.Id, saved.LanguagePairId);
        Assert.Equal(context.HouseMeaning.Id, saved.MeaningId);
        Assert.Equal(LearningStatus.New, saved.LearningStatus);
        Assert.Equal(0, saved.ReviewCount);
        Assert.Equal("house", saved.WordText);
        Assert.Equal("Haus", saved.MeaningText);
        Assert.Equal(1, await dbContext.UserMeanings.CountAsync());
    }

    [Fact]
    public async Task SavingSameMeaningTwice_DoesNotCreateDuplicate()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);
        var request = new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseMeaning.Id);

        var first = await service.SaveMeaningAsync(request);
        var second = await service.SaveMeaningAsync(request);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await dbContext.UserMeanings.CountAsync());
    }

    [Fact]
    public async Task ListSavedMeanings_ReturnsLanguagePairVocabulary()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);

        await service.SaveMeaningAsync(new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseMeaning.Id));
        await service.SaveMeaningAsync(new SaveUserMeaningRequest(context.LanguagePair.Id, context.BookMeaning.Id));

        var savedMeanings = await service.GetSavedMeaningsAsync(context.LanguagePair.Id);

        Assert.Equal(2, savedMeanings.Count);
        Assert.Contains(savedMeanings, item => item.MeaningId == context.HouseMeaning.Id);
        Assert.Contains(savedMeanings, item => item.MeaningId == context.BookMeaning.Id);
    }

    [Fact]
    public async Task RemoveSavedMeaning_DeletesUserMeaningOnly()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);
        var wordCountBeforeRemove = await dbContext.Words.CountAsync();
        var meaningCountBeforeRemove = await dbContext.Meanings.CountAsync();
        var saved = await service.SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseMeaning.Id));

        await service.RemoveMeaningAsync(saved.Id);

        Assert.Equal(0, await dbContext.UserMeanings.CountAsync());
        Assert.Equal(wordCountBeforeRemove, await dbContext.Words.CountAsync());
        Assert.Equal(meaningCountBeforeRemove, await dbContext.Meanings.CountAsync());
    }

    [Fact]
    public async Task SaveMeaning_RejectsMismatchedLanguagePair()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<ApplicationValidationException>(
            () => service.SaveMeaningAsync(
                new SaveUserMeaningRequest(context.LanguagePair.Id, context.ReverseMeaning.Id)));

        Assert.Equal(0, await dbContext.UserMeanings.CountAsync());
    }

    [Fact]
    public async Task RemoveSavedMeaning_DoesNotDeleteSharedDictionaryData()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);
        var saved = await service.SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseMeaning.Id));

        await service.RemoveMeaningAsync(saved.Id);

        Assert.True(await dbContext.Words.AnyAsync(word => word.Id == context.HouseWord.Id));
        Assert.True(await dbContext.Meanings.AnyAsync(meaning => meaning.Id == context.HouseMeaning.Id));
        Assert.Empty(await dbContext.CollectionItems.ToListAsync());
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static EfUserVocabularyService CreateService(LexiLoopDbContext dbContext)
    {
        return new EfUserVocabularyService(dbContext, new TestCurrentUserService(UserId));
    }

    private static async Task<VocabularyContext> SeedVocabularyContextAsync(LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var noun = new PartOfSpeech("Noun", "noun", 1);
        var languagePair = new UserLanguagePair(UserId, english.Id, german.Id);

        var houseWord = new Word("house", english.Id);
        var houseMeaning = new Meaning(houseWord, noun.Id, "Haus", german.Id);
        var bookWord = new Word("book", english.Id);
        var bookMeaning = new Meaning(bookWord, noun.Id, "Buch", german.Id);
        var reverseWord = new Word("Haus", german.Id);
        var reverseMeaning = new Meaning(reverseWord, noun.Id, "house", english.Id);

        dbContext.Languages.AddRange(english, german);
        dbContext.PartsOfSpeech.Add(noun);
        dbContext.UserLanguagePairs.Add(languagePair);
        dbContext.Words.AddRange(houseWord, bookWord, reverseWord);
        dbContext.Meanings.AddRange(houseMeaning, bookMeaning, reverseMeaning);
        await dbContext.SaveChangesAsync();

        return new VocabularyContext(
            languagePair,
            houseWord,
            houseMeaning,
            bookMeaning,
            reverseMeaning);
    }

    private sealed record VocabularyContext(
        UserLanguagePair LanguagePair,
        Word HouseWord,
        Meaning HouseMeaning,
        Meaning BookMeaning,
        Meaning ReverseMeaning);

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
