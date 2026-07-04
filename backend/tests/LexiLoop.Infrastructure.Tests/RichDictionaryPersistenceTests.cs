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
        var sense = new WordSense(word, verb.Id);
        var translation = new SenseTranslation(sense, targetLanguage.Id, "to go");
        word.AddForm("past", "ging", sense, verb.Id, tense: "past");
        word.AddGrammarProfile(sense, verb.Id, auxiliaryVerb: "sein", isIrregular: true);
        sense.AddExampleSentence(word, "Ich gehe nach Hause.", translation, translatedSentence: "I am going home.", difficultyLevel: "A1");
        word.AddPronunciation("gehen", sense, ipa: "geːən");

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.PartsOfSpeech.Add(verb);
        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.Add(translation);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedWord = await dbContext.Words
            .Include(existingWord => existingWord.Senses)
                .ThenInclude(existingSense => existingSense.Translations)
            .Include(existingWord => existingWord.Senses)
                .ThenInclude(existingSense => existingSense.ExampleSentences)
            .Include(existingWord => existingWord.Forms)
            .Include(existingWord => existingWord.GrammarProfiles)
            .Include(existingWord => existingWord.Pronunciations)
            .SingleAsync(existingWord => existingWord.Id == word.Id);

        Assert.Single(loadedWord.Forms);
        Assert.Single(loadedWord.GrammarProfiles);
        Assert.Single(loadedWord.Senses);
        Assert.Single(Assert.Single(loadedWord.Senses).Translations);
        Assert.Single(Assert.Single(loadedWord.Senses).ExampleSentences);
        Assert.Single(loadedWord.Pronunciations);
        Assert.Empty(dbContext.UserMeanings);
    }

    [Fact]
    public async Task Word_CanPersistMultipleGrammarProfiles()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var noun = new PartOfSpeech("Noun", "noun");
        var word = new Word("Haus", sourceLanguage.Id);
        var sense = new WordSense(word, noun.Id);
        var wordLevelProfile = word.AddGrammarProfile(partOfSpeechId: noun.Id, article: "das");
        var senseLevelProfile = word.AddGrammarProfile(sense, noun.Id, pluralForm: "Haeuser");

        dbContext.Languages.Add(sourceLanguage);
        dbContext.PartsOfSpeech.Add(noun);
        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedWord = await dbContext.Words
            .Include(existingWord => existingWord.GrammarProfiles)
            .SingleAsync(existingWord => existingWord.Id == word.Id);

        Assert.Equal(2, loadedWord.GrammarProfiles.Count);
        Assert.Contains(loadedWord.GrammarProfiles, profile => profile.Id == wordLevelProfile.Id && profile.SenseId is null);
        Assert.Contains(loadedWord.GrammarProfiles, profile => profile.Id == senseLevelProfile.Id && profile.SenseId == sense.Id);
    }

    [Fact]
    public async Task SameWordFormText_CanBePersistedForDifferentSensesAndSources()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var noun = new PartOfSpeech("Noun", "noun");
        var source = new DictionarySource("Test Source", DictionarySourceKind.Dataset);
        var secondSource = new DictionarySource("Second Source", DictionarySourceKind.Dataset);
        var word = new Word("Band", sourceLanguage.Id);
        var firstSense = new WordSense(word, noun.Id, definitionText: "music group");
        var secondSense = new WordSense(word, noun.Id, definitionText: "ribbon");

        word.AddForm("plural", "Baender", firstSense, noun.Id, sourceId: source.Id, sourceFormId: "first");
        word.AddForm("plural", "Baender", secondSense, noun.Id, sourceId: secondSource.Id, sourceFormId: "second");

        dbContext.Languages.Add(sourceLanguage);
        dbContext.PartsOfSpeech.Add(noun);
        dbContext.DictionarySources.AddRange(source, secondSource);
        dbContext.Words.Add(word);
        dbContext.WordSenses.AddRange(firstSense, secondSense);
        await dbContext.SaveChangesAsync();

        Assert.Equal(2, await dbContext.WordForms.CountAsync());
    }

    [Fact]
    public async Task EfLoadedSense_CreatesExampleSentenceWithReliableSourceLanguage()
    {
        await using var dbContext = CreateDbContext();

        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var verb = new PartOfSpeech("Verb", "verb");
        var word = new Word("gehen", sourceLanguage.Id);
        var sense = new WordSense(word, verb.Id);
        var translation = new SenseTranslation(sense, targetLanguage.Id, "to go");

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.PartsOfSpeech.Add(verb);
        dbContext.Words.Add(word);
        dbContext.WordSenses.Add(sense);
        dbContext.SenseTranslations.Add(translation);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loadedSense = await dbContext.WordSenses
            .SingleAsync(existingSense => existingSense.Id == sense.Id);
        var loadedTranslation = await dbContext.SenseTranslations
            .SingleAsync(existingTranslation => existingTranslation.Id == translation.Id);
        var loadedWord = await dbContext.Words
            .SingleAsync(existingWord => existingWord.Id == word.Id);

        loadedSense.EnsureBelongsToWord(loadedWord);
        var example = loadedSense.AddExampleSentence(
            loadedWord,
            "Ich gehe nach Hause.",
            loadedTranslation,
            translatedSentence: "I am going home.");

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
