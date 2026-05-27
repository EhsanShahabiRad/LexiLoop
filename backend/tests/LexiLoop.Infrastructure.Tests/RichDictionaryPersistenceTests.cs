using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class RichDictionaryPersistenceTests
{
    [Fact]
    public async Task RichDictionaryData_CanBePersistedAndLoaded()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var verb = new PartOfSpeech("Verb", "verb");
        var word = new Word("gehen", sourceLanguage.Id);
        word.AddForm("past", "ging", verb.Id, tense: "past");
        word.SetGrammarProfile(verb.Id, auxiliaryVerb: "sein", isIrregular: true);
        var meaning = new Meaning(word, verb.Id, "to go", targetLanguage.Id);
        meaning.AddExampleSentence("Ich gehe nach Hause.", "I am going home.", difficultyLevel: "A1");

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.PartsOfSpeech.Add(verb);
        dbContext.Words.Add(word);
        dbContext.Meanings.Add(meaning);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedWord = await dbContext.Words
            .Include(existingWord => existingWord.Forms)
            .Include(existingWord => existingWord.GrammarProfile)
            .SingleAsync(existingWord => existingWord.Id == word.Id);
        var loadedMeaning = await dbContext.Meanings
            .Include(existingMeaning => existingMeaning.ExampleSentences)
            .SingleAsync(existingMeaning => existingMeaning.Id == meaning.Id);

        loadedMeaning.EnsureSourceLanguageMatches(loadedWord);

        Assert.Single(loadedWord.Forms);
        Assert.NotNull(loadedWord.GrammarProfile);
        Assert.Single(loadedMeaning.ExampleSentences);
        Assert.Equal(sourceLanguage.Id, loadedMeaning.SourceLanguageId);
        Assert.Empty(dbContext.UserMeanings);
    }

    [Fact]
    public async Task EfLoadedMeaning_CreatesExampleSentenceWithReliableSourceLanguage()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var verb = new PartOfSpeech("Verb", "verb");
        var word = new Word("gehen", sourceLanguage.Id);
        var meaning = new Meaning(word, verb.Id, "to go", targetLanguage.Id);

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.PartsOfSpeech.Add(verb);
        dbContext.Words.Add(word);
        dbContext.Meanings.Add(meaning);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedMeaning = await dbContext.Meanings
            .SingleAsync(existingMeaning => existingMeaning.Id == meaning.Id);
        var loadedWord = await dbContext.Words
            .SingleAsync(existingWord => existingWord.Id == word.Id);

        loadedMeaning.EnsureSourceLanguageMatches(loadedWord);
        var example = loadedMeaning.AddExampleSentence(
            "Ich gehe nach Hause.",
            "I am going home.");

        Assert.Equal(sourceLanguage.Id, loadedMeaning.SourceLanguageId);
        Assert.Equal(sourceLanguage.Id, example.SourceLanguageId);
        Assert.Equal(targetLanguage.Id, example.TargetLanguageId);
    }

    [Fact]
    public async Task CollectionTags_CanBePersistedAndLoaded()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var languagePair = new UserLanguagePair(Guid.NewGuid(), sourceLanguage.Id, targetLanguage.Id);
        var collection = new Collection(languagePair, "Travel", tags: ["A1", "verbs"]);

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.UserLanguagePairs.Add(languagePair);
        dbContext.Collections.Add(collection);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedCollection = await dbContext.Collections
            .Include(existingCollection => existingCollection.CollectionTags)
            .SingleAsync(existingCollection => existingCollection.Id == collection.Id);

        Assert.Equal(["A1", "verbs"], loadedCollection.Tags);
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }
}
