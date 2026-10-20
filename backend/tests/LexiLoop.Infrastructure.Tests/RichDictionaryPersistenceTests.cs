using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class RichDictionaryPersistenceTests
{
    [Fact]
    public async Task LexemeOwnedDictionaryGraph_CanBePersistedAndLoaded()
    {
        await using var dbContext = CreateDbContext();
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var verb = new PartOfSpeech("Verb", "verb");
        var word = new Word("gehen", sourceLanguage.Id);
        var lexeme = word.AddLexeme(verb.Id);
        var sense = lexeme.AddSense(definitionLanguageId: targetLanguage.Id, definitionText: "move on foot");
        var translation = sense.AddTranslation(targetLanguage.Id, "to go");
        var form = lexeme.AddForm("past", "ging", tense: "past");
        lexeme.AddGrammarProfile("conjugation", primaryAuxiliaryVerb: "sein", isIrregular: true);
        lexeme.AddExampleSentence("Ich gehe nach Hause.", sense, translation, translatedSentence: "I am going home.");
        lexeme.AddPronunciation("gehen", sourceLanguage.Id, form, ipa: "ge-en");
        lexeme.AddLexicalRelation("synonym", sourceLanguage.Id, "laufen");

        dbContext.Languages.AddRange(sourceLanguage, targetLanguage);
        dbContext.PartsOfSpeech.Add(verb);
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var loadedWord = await dbContext.Words
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.Senses).ThenInclude(existing => existing.Translations)
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.Forms)
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.GrammarProfiles)
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.ExampleSentences)
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.Pronunciations)
            .Include(existing => existing.Lexemes).ThenInclude(existing => existing.LexicalRelations)
            .SingleAsync(existing => existing.Id == word.Id);

        var loadedLexeme = Assert.Single(loadedWord.Lexemes);
        Assert.Single(loadedLexeme.Senses);
        Assert.Single(Assert.Single(loadedLexeme.Senses).Translations);
        Assert.Single(loadedLexeme.Forms);
        Assert.Single(loadedLexeme.GrammarProfiles);
        Assert.Single(loadedLexeme.ExampleSentences);
        Assert.Single(loadedLexeme.Pronunciations);
        Assert.Equal(LexicalRelationResolutionStatus.Unresolved, Assert.Single(loadedLexeme.LexicalRelations).ResolutionStatus);
    }

    [Fact]
    public async Task OneWord_CanPersistMultipleLexemes()
    {
        await using var dbContext = CreateDbContext();
        var language = new Language("de", "German", "Deutsch");
        var adjective = new PartOfSpeech("Adjective", "adjective");
        var noun = new PartOfSpeech("Noun", "noun");
        var word = new Word("Gut", language.Id);
        word.AddLexeme(adjective.Id, displayOrder: 1).AddSense(definitionText: "good");
        word.AddLexeme(noun.Id, displayOrder: 2).AddSense(definitionText: "property");

        dbContext.Languages.Add(language);
        dbContext.PartsOfSpeech.AddRange(adjective, noun);
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var loaded = await dbContext.Words.Include(existing => existing.Lexemes).SingleAsync();

        Assert.Equal(2, loaded.Lexemes.Count);
    }

    [Fact]
    public async Task Pronunciation_CanPersistWithOrWithoutOptionalForm()
    {
        await using var dbContext = CreateDbContext();
        var language = new Language("de", "German", "Deutsch");
        var word = new Word("Haus", language.Id);
        var lexeme = word.AddLexeme();
        var form = lexeme.AddForm("plural", "Haeuser");
        var basePronunciation = lexeme.AddPronunciation("Haus", language.Id);
        var formPronunciation = lexeme.AddPronunciation("Haeuser", language.Id, form);

        dbContext.Languages.Add(language);
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var loaded = await dbContext.Pronunciations.OrderBy(existing => existing.Text).ToArrayAsync();

        Assert.Contains(loaded, pronunciation => pronunciation.Id == basePronunciation.Id && pronunciation.WordFormId is null);
        Assert.Contains(loaded, pronunciation => pronunciation.Id == formPronunciation.Id && pronunciation.WordFormId == form.Id);
    }

    [Fact]
    public async Task DictionarySourceProvenanceAndLocalRelationSenseOwnership_CanBePersisted()
    {
        await using var dbContext = CreateDbContext();
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var source = new DictionarySource(
            "Reviewed fixture",
            DictionarySourceKind.Manual,
            version: "1",
            sourceUrl: "https://example.test/source");
        var word = new Word("Haus", sourceLanguage.Id);
        var lexeme = word.AddLexeme(sourceId: source.Id, sourceUrl: "https://example.test/lexeme");
        var sense = lexeme.AddSense(definitionText: "a dwelling", sourceId: source.Id, sourceUrl: "https://example.test/sense");
        var relation = lexeme.AddLexicalRelation("synonym", sourceLanguage.Id, "Gebaeude", sourceSense: sense, sourceId: source.Id);

        dbContext.Languages.Add(sourceLanguage);
        dbContext.DictionarySources.Add(source);
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var loadedLexeme = await dbContext.WordLexemes.SingleAsync();
        var loadedSense = await dbContext.WordSenses.SingleAsync();
        var loadedRelation = await dbContext.LexicalRelations.SingleAsync();

        Assert.Equal(source.Id, loadedLexeme.SourceId);
        Assert.Equal("https://example.test/lexeme", loadedLexeme.SourceUrl);
        Assert.Equal(source.Id, loadedSense.SourceId);
        Assert.Equal("https://example.test/sense", loadedSense.SourceUrl);
        Assert.Equal(source.Id, loadedRelation.SourceId);
        Assert.Equal(sense.Id, loadedRelation.SourceSenseId);
        Assert.Equal(relation.Id, loadedRelation.Id);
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

        var loaded = await dbContext.Collections.Include(existing => existing.CollectionTags).SingleAsync();

        Assert.Equal(["A1", "verbs"], loaded.Tags);
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }
}
