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
        Assert.Equal("house", result.QueryText);
        Assert.Empty(result.Matches);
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
        var returnedSense = Assert.Single(Assert.Single(result.Matches).Lexeme.Senses);
        Assert.Empty(returnedSense.Translations);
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
        var match = Assert.Single(result.Matches);
        Assert.Equal("headword", match.MatchType);
        Assert.Equal("house", match.Word.NormalizedText);
        Assert.Equal("Word", match.Lexeme.EntryKind);
        Assert.Equal(context.Noun.Id, match.Lexeme.PartOfSpeechId);
        Assert.Equal("Haus", Assert.Single(Assert.Single(match.Lexeme.Senses).Translations).TranslationText);
    }

    [Fact]
    public async Task Lookup_ReturnsDistinctMatchesAcrossMultipleLexemes()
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

        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(2, result.Matches.Select(match => match.Lexeme.Id).Distinct().Count());
        Assert.Equal(2, result.Matches.Sum(match => match.Lexeme.Senses.Sum(sense => sense.Translations.Count)));
    }

    [Fact]
    public async Task Lookup_UsesSearchTextButOrdersExactCaseSensitiveIdentityFirst()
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

        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(upper.Id, result.Matches[0].Word.Id);
        Assert.Equal(lower.Id, result.Matches[1].Word.Id);
    }

    [Fact]
    public async Task InflectedForm_ReturnsCanonicalWordAndDeduplicatesLexeme()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("gehen", context.German.Id);
        var lexeme = word.AddLexeme(context.Verb.Id);
        var preterite = lexeme.AddForm("preterite", "ging", tense: "preterite", displayOrder: 1);
        var finite = lexeme.AddForm(
            "finite_verb_form",
            "ging",
            tense: "preterite",
            grammaticalNumber: "singular",
            displayOrder: 2);
        lexeme.AddSense().AddTranslation(context.English.Id, "to go");
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("de", "en", "ging"));

        Assert.True(result.Found);
        var match = Assert.Single(result.Matches);
        Assert.Equal("inflected_form", match.MatchType);
        Assert.Equal(word.Id, match.Word.Id);
        Assert.Equal("gehen", match.Word.NormalizedText);
        Assert.Equal(lexeme.Id, match.Lexeme.Id);
        Assert.Equal(2, match.MatchedFormIds.Count);
        Assert.Contains(preterite.Id, match.MatchedFormIds);
        Assert.Contains(finite.Id, match.MatchedFormIds);
        Assert.Equal(2, match.Lexeme.Forms.Count(form => form.FormText == "ging"));
    }

    [Fact]
    public async Task SurfaceTextThatIsHeadwordAndInflectedForm_ReturnsBothLexemes()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);

        var directWord = new Word("ging", context.German.Id);
        var directLexeme = directWord.AddLexeme(context.Noun.Id);
        directLexeme.AddSense().AddTranslation(context.English.Id, "direct entry");

        var canonicalWord = new Word("gehen", context.German.Id);
        var formLexeme = canonicalWord.AddLexeme(context.Verb.Id);
        var matchedForm = formLexeme.AddForm("preterite", "ging", tense: "preterite");
        formLexeme.AddSense().AddTranslation(context.English.Id, "to go");

        dbContext.Words.AddRange(directWord, canonicalWord);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("de", "en", "ging"));

        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(directLexeme.Id, result.Matches[0].Lexeme.Id);
        Assert.Equal("headword", result.Matches[0].MatchType);
        var formMatch = result.Matches.Single(match => match.Lexeme.Id == formLexeme.Id);
        Assert.Equal("inflected_form", formMatch.MatchType);
        Assert.Equal(matchedForm.Id, Assert.Single(formMatch.MatchedFormIds));
    }

    [Fact]
    public async Task Lookup_ReturnsLexemeOwnedDataOnceAndKeepsSenseExamplesScoped()
    {
        await using var dbContext = CreateDbContext();
        var context = await SeedBasicsAsync(dbContext);
        var word = new Word("gehen", context.German.Id);
        var lexeme = word.AddLexeme(context.Verb.Id);
        var firstSense = lexeme.AddSense(definitionText: "move on foot", displayOrder: 1);
        firstSense.AddTranslation(context.English.Id, "to walk");
        var secondSense = lexeme.AddSense(definitionText: "function", displayOrder: 2);
        secondSense.AddTranslation(context.English.Id, "to work");
        lexeme.AddForm("preterite", "ging", tense: "preterite");
        lexeme.AddGrammarProfile("verb", isIrregular: true);
        lexeme.AddPronunciation("gehen", context.German.Id, ipa: "/geːən/");
        lexeme.AddExampleSentence(
            "Gehen hilft.",
            translatedSentence: "Walking helps.",
            targetLanguageId: context.English.Id,
            displayOrder: 1);
        lexeme.AddExampleSentence(
            "Ich gehe.",
            sense: firstSense,
            translatedSentence: "I walk.",
            targetLanguageId: context.English.Id,
            displayOrder: 2);
        dbContext.Words.Add(word);
        await dbContext.SaveChangesAsync();

        var result = await CreateService(dbContext).LookupAsync(new DictionaryLookupRequest("de", "en", "gehen"));

        var returnedLexeme = Assert.Single(result.Matches).Lexeme;
        Assert.Single(returnedLexeme.Forms);
        Assert.Single(returnedLexeme.GrammarProfiles);
        Assert.Single(returnedLexeme.Pronunciations);
        Assert.Single(returnedLexeme.Examples);
        Assert.Single(returnedLexeme.Senses.Single(sense => sense.Id == firstSense.Id).Examples);
        Assert.Empty(returnedLexeme.Senses.Single(sense => sense.Id == secondSense.Id).Examples);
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

        var translations = Assert.Single(Assert.Single(result.Matches).Lexeme.Senses).Translations;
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

        var returnedTranslation = Assert.Single(Assert.Single(Assert.Single(result.Matches).Lexeme.Senses).Translations);
        Assert.False(returnedTranslation.IsSaved);
    }

    [Fact]
    public async Task ImportedLabelsReachLookupAndResolveWithoutRewritingStoredRows()
    {
        await using var db = CreateDbContext();
        var context = await SeedBasicsAsync(db);
        var word = new Word("anrufen", context.German.Id);
        var sense = word.AddLexeme(context.Verb.Id).AddSense(
            featuresJson: """{"tags":["literary"],"topics":["religion"]}""");
        sense.AddTranslation(context.English.Id, "to call upon");
        db.Words.Add(word);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);
        var lookup = await service.LookupAsync(new("de", "en", "anrufen"));
        var lookupSense = Assert.Single(Assert.Single(lookup.Matches).Lexeme.Senses);
        Assert.Equal("literary", lookupSense.RegisterLabel);
        Assert.Equal("religion", lookupSense.DomainLabel);
        var resolved = await service.FindAsync(new("anrufen", "de", "de", "en", "de-verb-v1", DateTime.UtcNow));
        var resolvedSense = Assert.Single(Assert.Single(resolved).Lexeme.Senses);
        Assert.Equal("literary", resolvedSense.RegisterLabel);
        Assert.Equal("religion", resolvedSense.DomainLabel);
        var persisted = await db.WordSenses.AsNoTracking().SingleAsync();
        Assert.Null(persisted.RegisterLabel);
        Assert.Null(persisted.DomainLabel);
        Assert.Equal(sense.FeaturesJson, persisted.FeaturesJson);
        Assert.Empty(db.ChangeTracker.Entries());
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
