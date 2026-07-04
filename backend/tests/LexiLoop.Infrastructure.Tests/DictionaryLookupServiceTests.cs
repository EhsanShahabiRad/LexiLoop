using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryLookupServiceTests
{
    private static readonly Guid UserId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void Lookup_service_does_not_require_external_translation_provider()
    {
        var constructor = Assert.Single(typeof(EfDictionaryLookupService).GetConstructors());

        Assert.DoesNotContain(
            constructor.GetParameters(),
            parameter => parameter.ParameterType == typeof(ITranslationProvider));
    }

    [Fact]
    public async Task Missing_word_returns_not_found_without_creating_dictionary_data()
    {
        await using var dbContext = CreateDbContext();
        await SeedDictionaryBasicsAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.False(result.Found);
        Assert.True(result.IsCached);
        Assert.Null(result.Word);
        Assert.Empty(result.Senses);
        Assert.Equal(0, await dbContext.Words.CountAsync());
        Assert.Equal(0, await dbContext.WordSenses.CountAsync());
        Assert.Equal(0, await dbContext.SenseTranslations.CountAsync());
    }

    [Fact]
    public async Task Existing_word_without_target_translation_returns_word_without_creating_fallback_data()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedDictionaryBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var sense = new WordSense(word, context.Unknown.Id, definitionText: "building for living");
        var germanTranslation = new SenseTranslation(sense, context.German.Id, "Haus");

        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.Add(germanTranslation);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "fa", "house"));

        Assert.True(result.Found);
        Assert.True(result.IsCached);
        Assert.NotNull(result.Word);
        var returnedSense = Assert.Single(result.Senses);
        Assert.Empty(returnedSense.Translations);
        Assert.Equal(1, await dbContext.Words.CountAsync());
        Assert.Equal(1, await dbContext.WordSenses.CountAsync());
        Assert.Equal(1, await dbContext.SenseTranslations.CountAsync());
    }

    [Fact]
    public async Task Existing_word_with_target_translation_returns_database_result()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedDictionaryBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var sense = new WordSense(word, context.Unknown.Id);
        var translation = new SenseTranslation(sense, context.German.Id, "Haus");

        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.Add(translation);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.True(result.Found);
        Assert.True(result.IsCached);
        Assert.Equal("house", result.Word!.NormalizedText);
        var returnedTranslation = Assert.Single(Assert.Single(result.Senses).Translations);
        Assert.Equal("Haus", returnedTranslation.TranslationText);
        Assert.False(returnedTranslation.IsSaved);
    }

    [Fact]
    public async Task Lookup_can_return_multiple_existing_translations()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedDictionaryBasicsAsync(dbContext);
        var word = new Word("take", context.English.Id);
        var firstSense = new WordSense(word, context.Unknown.Id, definitionText: "move with oneself", displayOrder: 1);
        var secondSense = new WordSense(word, context.Unknown.Id, definitionText: "accept", displayOrder: 2);
        var firstTranslation = new SenseTranslation(firstSense, context.German.Id, "nehmen");
        var secondTranslation = new SenseTranslation(secondSense, context.German.Id, "akzeptieren");

        dbContext.Words.Add(word);
        dbContext.WordSenses.AddRange(firstSense, secondSense);
        dbContext.SenseTranslations.AddRange(firstTranslation, secondTranslation);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "take"));

        Assert.True(result.Found);
        Assert.Equal(2, result.Senses.Sum(sense => sense.Translations.Count));
    }

    [Fact]
    public async Task Saved_translation_is_marked_saved_for_requested_language_pair()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedDictionaryBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var sense = new WordSense(word, context.Unknown.Id);
        var savedTranslation = new SenseTranslation(sense, context.German.Id, "Haus");
        var unsavedTranslation = new SenseTranslation(sense, context.German.Id, "Gebaeude");
        var userMeaning = new UserMeaning(context.EnglishGermanPair, savedTranslation, sense, word);

        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.AddRange(savedTranslation, unsavedTranslation);
        dbContext.UserMeanings.Add(userMeaning);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house", context.EnglishGermanPair.Id));

        var translations = Assert.Single(result.Senses).Translations;
        Assert.True(translations.Single(translation => translation.Id == savedTranslation.Id).IsSaved);
        Assert.False(translations.Single(translation => translation.Id == unsavedTranslation.Id).IsSaved);
    }

    [Fact]
    public async Task Saved_state_is_language_pair_specific()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedDictionaryBasicsAsync(dbContext);
        var otherUsersPair = new UserLanguagePair(Guid.NewGuid(), context.English.Id, context.German.Id);
        var word = new Word("house", context.English.Id);
        var sense = new WordSense(word, context.Unknown.Id);
        var translation = new SenseTranslation(sense, context.German.Id, "Haus");
        var otherUsersMeaning = new UserMeaning(otherUsersPair, translation, sense, word);

        dbContext.UserLanguagePairs.Add(otherUsersPair);
        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.Add(translation);
        dbContext.UserMeanings.Add(otherUsersMeaning);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house", context.EnglishGermanPair.Id));

        Assert.False(Assert.Single(Assert.Single(result.Senses).Translations).IsSaved);
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static EfDictionaryLookupService CreateService(LexiLoopDbContext dbContext)
    {
        return new EfDictionaryLookupService(dbContext, new TestCurrentUserService(UserId));
    }

    private static async Task<DictionaryContext> SeedDictionaryBasicsAsync(
        LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var persian = new Language("fa", "Persian", "Persian", 3);
        var unknown = new PartOfSpeech("Unknown", "unknown", 99);
        var englishGermanPair = new UserLanguagePair(UserId, english.Id, german.Id);
        var englishPersianPair = new UserLanguagePair(UserId, english.Id, persian.Id);

        dbContext.Languages.AddRange(english, german, persian);
        dbContext.PartsOfSpeech.Add(unknown);
        dbContext.UserLanguagePairs.AddRange(englishGermanPair, englishPersianPair);
        await dbContext.SaveChangesAsync();

        return new DictionaryContext(english, german, persian, unknown, englishGermanPair, englishPersianPair);
    }

    private sealed record DictionaryContext(
        Language English,
        Language German,
        Language Persian,
        PartOfSpeech Unknown,
        UserLanguagePair EnglishGermanPair,
        UserLanguagePair EnglishPersianPair);

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
