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
    public void LookupService_DoesNotRequireExternalTranslationProvider()
    {
        var constructor = Assert.Single(typeof(EfDictionaryLookupService).GetConstructors());

        Assert.DoesNotContain(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(ITranslationProvider));
    }

    [Fact]
    public async Task MissingWord_ReturnsNotFoundWithoutCreatingDictionaryData()
    {
        await using var dbContext = CreateDbContext();
        await SeedBasicsAsync(dbContext);

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.False(result.Found);
        Assert.True(result.IsCached);
        Assert.Null(result.Word);
        Assert.Empty(result.Senses);
        Assert.Empty(await dbContext.Words.ToArrayAsync());
        Assert.Empty(await dbContext.WordLexemes.ToArrayAsync());
        Assert.Empty(await dbContext.WordSenses.ToArrayAsync());
    }

    [Fact]
    public async Task ExistingWordWithoutRequestedTranslation_ReturnsSenseWithoutFallbackData()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var lexeme = word.AddLexeme(context.Noun.Id);
        var sense = lexeme.AddSense(definitionText: "building for living");
        sense.AddTranslation(context.German.Id, "Haus");
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("en", "fr", "house"));

        Assert.True(result.Found);
        Assert.Empty(Assert.Single(result.Senses).Translations);
        Assert.Single(await dbContext.SenseTranslations.ToArrayAsync());
    }

    [Fact]
    public async Task ExistingWordWithTranslation_ReturnsLexemeBackedDatabaseResult()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var lexeme = word.AddLexeme(context.Noun.Id, LexicalEntryKind.Word);
        lexeme.AddSense().AddTranslation(context.German.Id, "Haus");
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.True(result.Found);
        Assert.Equal("house", result.Word!.NormalizedText);
        Assert.Equal("Word", result.Word.EntryKind);
        var returnedSense = Assert.Single(result.Senses);
        Assert.Equal(context.Noun.Id, returnedSense.PartOfSpeechId);
        Assert.Equal("Haus", Assert.Single(returnedSense.Translations).TranslationText);
    }

    [Fact]
    public async Task Lookup_ReturnsTranslationsAcrossMultipleLexemes()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("take", context.English.Id);
        word.AddLexeme(context.Verb.Id, displayOrder: 1)
            .AddSense(definitionText: "move with oneself", displayOrder: 1)
            .AddTranslation(context.German.Id, "nehmen");
        word.AddLexeme(context.Noun.Id, displayOrder: 2)
            .AddSense(definitionText: "a recorded scene", displayOrder: 1)
            .AddTranslation(context.German.Id, "Aufnahme");
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("en", "de", "take"));

        Assert.Equal(2, result.Senses.Count);
        Assert.Equal(2, result.Senses.Sum(sense => sense.Translations.Count));
    }

    [Fact]
    public async Task Lookup_UsesSearchTextButPrefersExactCaseSensitiveIdentity()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var upper = new Word("Gut", context.German.Id);
        upper.AddLexeme(context.Noun.Id).AddSense().AddTranslation(context.English.Id, "property");
        var lower = new Word("gut", context.German.Id);
        lower.AddLexeme(context.Noun.Id).AddSense().AddTranslation(context.English.Id, "good");
        dbContext.Words.AddRange(upper, lower);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("de", "en", "Gut"));

        Assert.Equal(upper.Id, result.Word!.Id);
    }

    [Fact]
    public async Task SavedTranslation_IsMarkedOnlyForRequestedLanguagePair()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("house", context.English.Id);
        var lexeme = word.AddLexeme(context.Noun.Id);
        var sense = lexeme.AddSense();
        var savedTranslation = sense.AddTranslation(context.German.Id, "Haus");
        var unsavedTranslation = sense.AddTranslation(context.German.Id, "Gebaeude");
        var userMeaning = new UserMeaning(context.EnglishGermanPair, savedTranslation, sense, lexeme, word);
        dbContext.Words.Add(word);
        dbContext.UserMeanings.Add(userMeaning);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(
            new DictionaryLookupRequest("en", "de", "house", context.EnglishGermanPair.Id));

        var translations = Assert.Single(result.Senses).Translations;
        Assert.True(translations.Single(translation => translation.Id == savedTranslation.Id).IsSaved);
        Assert.False(translations.Single(translation => translation.Id == unsavedTranslation.Id).IsSaved);
    }

    [Fact]
    public async Task SavedState_IsUserAndLanguagePairSpecific()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var otherPair = new UserLanguagePair(Guid.NewGuid(), context.English.Id, context.German.Id);
        var word = new Word("house", context.English.Id);
        var lexeme = word.AddLexeme(context.Noun.Id);
        var sense = lexeme.AddSense();
        var translation = sense.AddTranslation(context.German.Id, "Haus");
        dbContext.UserLanguagePairs.Add(otherPair);
        dbContext.Words.Add(word);
        dbContext.UserMeanings.Add(new UserMeaning(otherPair, translation, sense, lexeme, word));
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(
            new DictionaryLookupRequest("en", "de", "house", context.EnglishGermanPair.Id));

        Assert.False(Assert.Single(Assert.Single(result.Senses).Translations).IsSaved);
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        return new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
    }

    private static EfDictionaryLookupService CreateService(LexiLoopDbContext dbContext)
    {
        return new EfDictionaryLookupService(dbContext, new TestCurrentUserService(UserId));
    }

    private static async Task<DictionaryContext> SeedBasicsAsync(LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var french = new Language("fr", "French", "Francais", 3);
        var noun = new PartOfSpeech("Noun", "noun", 1);
        var verb = new PartOfSpeech("Verb", "verb", 2);
        var englishGermanPair = new UserLanguagePair(UserId, english.Id, german.Id);

        dbContext.Languages.AddRange(english, german, french);
        dbContext.PartsOfSpeech.AddRange(noun, verb);
        dbContext.UserLanguagePairs.Add(englishGermanPair);
        await dbContext.SaveChangesAsync();

        return new DictionaryContext(english, german, french, noun, verb, englishGermanPair);
    }

    private sealed record DictionaryContext(
        Language English,
        Language German,
        Language French,
        PartOfSpeech Noun,
        PartOfSpeech Verb,
        UserLanguagePair EnglishGermanPair);

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
