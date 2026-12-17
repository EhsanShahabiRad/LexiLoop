using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Collections;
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
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id));

        Assert.Equal(context.LanguagePair.Id, saved.LanguagePairId);
        Assert.Equal(context.HouseTranslation.Id, saved.SenseTranslationId);
        Assert.Equal(LearningStatus.New, saved.LearningStatus);
        Assert.Equal(0, saved.ReviewCount);
        Assert.Equal("house", saved.WordText);
        Assert.Equal("Haus", saved.TranslationText);
        Assert.Equal(1, await dbContext.UserMeanings.CountAsync());
    }

    [Fact]
    public async Task SavingSameMeaningTwice_DoesNotCreateDuplicate()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);
        var request = new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id);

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

        await service.SaveMeaningAsync(new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id));
        await service.SaveMeaningAsync(new SaveUserMeaningRequest(context.LanguagePair.Id, context.BookTranslation.Id));

        var savedMeanings = await service.GetSavedMeaningsAsync(context.LanguagePair.Id);

        Assert.Equal(2, savedMeanings.Count);
        Assert.Contains(savedMeanings, item => item.SenseTranslationId == context.HouseTranslation.Id);
        Assert.Contains(savedMeanings, item => item.SenseTranslationId == context.BookTranslation.Id);
    }

    [Fact]
    public async Task RemoveSavedMeaning_DeletesUserMeaningOnly()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedVocabularyContextAsync(dbContext);
        var service = CreateService(dbContext);
        var wordCountBeforeRemove = await dbContext.Words.CountAsync();
        var translationCountBeforeRemove = await dbContext.SenseTranslations.CountAsync();
        var saved = await service.SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id));

        await service.RemoveMeaningAsync(saved.Id);

        Assert.Equal(0, await dbContext.UserMeanings.CountAsync());
        Assert.Equal(wordCountBeforeRemove, await dbContext.Words.CountAsync());
        Assert.Equal(translationCountBeforeRemove, await dbContext.SenseTranslations.CountAsync());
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
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id));

        await service.RemoveMeaningAsync(saved.Id);

        Assert.True(await dbContext.Words.AnyAsync(word => word.Id == context.HouseWord.Id));
        Assert.True(await dbContext.SenseTranslations.AnyAsync(translation => translation.Id == context.HouseTranslation.Id));
        Assert.Empty(await dbContext.CollectionItems.ToListAsync());
    }

    [Fact]
    public async Task DefaultSave_CreatesLeitnerMembershipAndIsIdempotent()
    {
        await using var db = CreateDbContext();
        var context = await SeedVocabularyContextAsync(db);
        var service = CreateService(db);
        var request = new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id);
        var first = await service.SaveMeaningAsync(request);
        var second = await service.SaveMeaningAsync(request);
        var leitner = Assert.Single(await db.Collections.ToListAsync());
        Assert.True(leitner.IsSystem);
        Assert.Equal(CollectionKind.Leitner, leitner.Kind);
        var item = Assert.Single(await db.CollectionItems.ToListAsync());
        Assert.Equal(leitner.Id, item.CollectionId);
        Assert.Equal(first.Id, item.UserMeaningId);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(await db.UserMeanings.ToListAsync());
    }

    [Fact]
    public async Task CustomSave_AddsOnlyRequestedMembershipAndPreservesExistingLearningState()
    {
        await using var db = CreateDbContext();
        var context = await SeedVocabularyContextAsync(db);
        var travel = new Collection(context.LanguagePair, "Travel");
        db.Collections.Add(travel);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var customRequest = new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id, travel.Id);
        var first = await service.SaveMeaningAsync(customRequest);
        Assert.Single(await db.Collections.ToListAsync());
        Assert.Equal(travel.Id, Assert.Single(await db.CollectionItems.ToListAsync()).CollectionId);
        var meaning = await db.UserMeanings.SingleAsync();
        meaning.ChangeLearningStatus(LearningStatus.Learning);
        meaning.RecordReview(true, DateTime.UtcNow);
        await db.SaveChangesAsync();
        var second = await service.SaveMeaningAsync(new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id));
        await service.SaveMeaningAsync(customRequest);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(LearningStatus.Learning, second.LearningStatus);
        Assert.Equal(1, second.ReviewCount);
        Assert.Equal(first.AddedAtUtc, second.AddedAtUtc);
        Assert.Single(await db.UserMeanings.ToListAsync());
        Assert.Equal(2, await db.CollectionItems.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_RejectsMissingOrOtherUsersCollectionBeforeCreatingPersonalData(bool foreign)
    {
        await using var db = CreateDbContext();
        var context = await SeedVocabularyContextAsync(db);
        var target = Guid.Empty;
        if (foreign)
        {
            var otherPair = new UserLanguagePair(Guid.NewGuid(), context.LanguagePair.SourceLanguageId, context.LanguagePair.TargetLanguageId);
            var other = new Collection(otherPair, "Private");
            db.UserLanguagePairs.Add(otherPair);
            db.Collections.Add(other);
            await db.SaveChangesAsync();
            target = other.Id;
        }
        await Assert.ThrowsAsync<ApplicationValidationException>(() => CreateService(db).SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id, target)));
        Assert.Empty(await db.UserMeanings.ToListAsync());
        Assert.Empty(await db.CollectionItems.ToListAsync());
    }

    [Fact]
    public async Task DefaultSave_DoesNotRenameConflictingCustomLeitnerOrSavePartially()
    {
        await using var db = CreateDbContext();
        var context = await SeedVocabularyContextAsync(db);
        db.Collections.Add(new Collection(context.LanguagePair, "Leitner"));
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ApplicationValidationException>(() => CreateService(db).SaveMeaningAsync(
            new SaveUserMeaningRequest(context.LanguagePair.Id, context.HouseTranslation.Id)));
        Assert.False((await db.Collections.SingleAsync()).IsSystem);
        Assert.Empty(await db.UserMeanings.ToListAsync());
        Assert.Empty(await db.CollectionItems.ToListAsync());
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
        var houseLexeme = houseWord.AddLexeme(noun.Id);
        var houseSense = houseLexeme.AddSense();
        var houseTranslation = houseSense.AddTranslation(german.Id, "Haus");
        var bookWord = new Word("book", english.Id);
        var bookLexeme = bookWord.AddLexeme(noun.Id);
        var bookSense = bookLexeme.AddSense();
        var bookTranslation = bookSense.AddTranslation(german.Id, "Buch");
        var reverseWord = new Word("Haus", german.Id);
        var reverseLexeme = reverseWord.AddLexeme(noun.Id);
        var reverseSense = reverseLexeme.AddSense();
        var reverseTranslation = reverseSense.AddTranslation(english.Id, "house");

        dbContext.Languages.AddRange(english, german);
        dbContext.PartsOfSpeech.Add(noun);
        dbContext.UserLanguagePairs.Add(languagePair);
        dbContext.Words.AddRange(houseWord, bookWord, reverseWord);
        await dbContext.SaveChangesAsync();

        return new VocabularyContext(
            languagePair,
            houseWord,
            houseTranslation,
            bookTranslation,
            reverseTranslation);
    }

    private sealed record VocabularyContext(
        UserLanguagePair LanguagePair,
        Word HouseWord,
        SenseTranslation HouseTranslation,
        SenseTranslation BookTranslation,
        SenseTranslation ReverseMeaning);

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
