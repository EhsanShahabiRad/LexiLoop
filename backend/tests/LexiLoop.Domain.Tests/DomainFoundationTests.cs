using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Domain.Tests;

public sealed class DomainFoundationTests
{
    [Fact]
    public void LanguagePair_CannotHaveSameSourceAndTargetLanguage()
    {
        var languageId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new UserLanguagePair(Guid.NewGuid(), languageId, languageId));
    }

    [Fact]
    public void Word_SeparatesCaseSensitiveIdentityFromSearchText()
    {
        var upper = new Word("  Haus  ", Guid.NewGuid());
        var lower = new Word("haus", upper.LanguageId);
        var sharpS = new Word("Maß", upper.LanguageId);
        var doubleS = new Word("Mass", upper.LanguageId);

        Assert.Equal("Haus", upper.NormalizedText);
        Assert.Equal("haus", upper.SearchText);
        Assert.NotEqual(upper.NormalizedText, lower.NormalizedText);
        Assert.NotEqual(sharpS.NormalizedText, doubleS.NormalizedText);
        Assert.Throws<ArgumentException>(() => new Word(" ", Guid.NewGuid()));
    }

    [Fact]
    public void Word_CanOwnMultipleLexemesWithPosAndEntryKind()
    {
        var word = new Word("gut", Guid.NewGuid());
        var adjective = new PartOfSpeech("Adjective", "adjective");
        var noun = new PartOfSpeech("Noun", "noun");

        var adjectiveLexeme = word.AddLexeme(adjective.Id, LexicalEntryKind.Word, displayOrder: 1);
        var nounLexeme = word.AddLexeme(noun.Id, LexicalEntryKind.Word, displayOrder: 2);

        Assert.Equal(2, word.Lexemes.Count);
        Assert.Equal(adjective.Id, adjectiveLexeme.PartOfSpeechId);
        Assert.Equal(LexicalEntryKind.Word, adjectiveLexeme.EntryKind);
        Assert.Equal(noun.Id, nounLexeme.PartOfSpeechId);
        Assert.DoesNotContain(typeof(Word).GetProperties(), property => property.Name == "EntryKind");
    }

    [Fact]
    public void WordSense_ConnectsToWordOnlyThroughLexeme()
    {
        var word = new Word("gehen", Guid.NewGuid());
        var lexeme = word.AddLexeme(new PartOfSpeech("Verb", "verb").Id);

        var sense = lexeme.AddSense(definitionText: "movement on foot");

        Assert.Equal(lexeme.Id, sense.WordLexemeId);
        Assert.DoesNotContain(typeof(WordSense).GetProperties(), property => property.Name is "WordId" or "PartOfSpeechId");
        sense.EnsureBelongsToLexeme(lexeme);
    }

    [Fact]
    public void Lexeme_OwnsFormsGrammarProfilesAndPronunciations()
    {
        var word = new Word("gehen", Guid.NewGuid());
        var lexeme = word.AddLexeme(new PartOfSpeech("Verb", "verb").Id);
        var form = lexeme.AddForm("past", "ging", tense: "past");
        var profile = lexeme.AddGrammarProfile("conjugation", primaryAuxiliaryVerb: "sein", isIrregular: true);
        var pronunciation = lexeme.AddPronunciation("gehen", word.LanguageId, form, ipa: "geːən");

        Assert.Equal(lexeme.Id, form.WordLexemeId);
        Assert.Equal(lexeme.Id, profile.WordLexemeId);
        Assert.Equal(lexeme.Id, pronunciation.WordLexemeId);
        Assert.Equal(form.Id, pronunciation.WordFormId);
        Assert.Single(lexeme.Forms);
        Assert.Single(lexeme.GrammarProfiles);
        Assert.Single(lexeme.Pronunciations);
    }

    [Fact]
    public void Pronunciation_CanBelongToLexemeWithoutForm()
    {
        var word = new Word("Haus", Guid.NewGuid());
        var lexeme = word.AddLexeme();

        var pronunciation = lexeme.AddPronunciation("Haus", word.LanguageId, ipa: "haʊs");

        Assert.Null(pronunciation.WordFormId);
    }

    [Fact]
    public void LexicalRelation_CanRemainUnresolvedAndKeepLocalSourceSense()
    {
        var word = new Word("Haus", Guid.NewGuid());
        var lexeme = word.AddLexeme();
        var sense = lexeme.AddSense(definitionText: "a dwelling");

        var relation = lexeme.AddLexicalRelation("synonym", word.LanguageId, "Gebäude", sourceSense: sense);

        Assert.Equal(LexicalRelationResolutionStatus.Unresolved, relation.ResolutionStatus);
        Assert.Equal(sense.Id, relation.SourceSenseId);
        Assert.Null(relation.TargetWordId);
        Assert.Equal("Gebäude", relation.NormalizedTargetText);
        Assert.Equal("gebäude", relation.TargetSearchText);
    }

    [Fact]
    public void SenseTranslation_BelongsToSenseAndPreservesIdentityText()
    {
        var context = CreateVocabularyContext();

        Assert.Equal(context.Sense.Id, context.Translation.SenseId);
        Assert.Equal(context.LanguagePair.TargetLanguageId, context.Translation.TargetLanguageId);
        Assert.Equal("Home", context.Translation.NormalizedTranslationText);
        Assert.Equal("home", context.Translation.SearchTranslationText);
    }

    [Fact]
    public void Lexeme_CanOwnSenseScopedExampleSentence()
    {
        var context = CreateVocabularyContext();

        var example = context.Lexeme.AddExampleSentence(
            "Das Haus ist groß.",
            context.Sense,
            context.Translation,
            translatedSentence: "The house is large.",
            difficultyLevel: "A1");

        Assert.Single(context.Lexeme.ExampleSentences);
        Assert.Equal(context.Sense.Id, example.SenseId);
        Assert.Equal(context.Translation.Id, example.SenseTranslationId);
        Assert.Equal("A1", example.DifficultyLevel);
    }

    [Fact]
    public void UserMeaning_BelongsToCompatibleLanguagePairAndStoresLearningState()
    {
        var context = CreateVocabularyContext();
        var userMeaning = new UserMeaning(
            context.LanguagePair,
            context.Translation,
            context.Sense,
            context.Lexeme,
            context.Word);

        userMeaning.ChangeLearningStatus(LearningStatus.Learning);
        userMeaning.RecordReview(true, DateTime.UtcNow);

        Assert.Equal(context.LanguagePair.Id, userMeaning.LanguagePairId);
        Assert.Equal(context.Translation.Id, userMeaning.SenseTranslationId);
        Assert.Equal(LearningStatus.Learning, userMeaning.LearningStatus);
        Assert.Equal(1, userMeaning.ReviewCount);
        Assert.Equal(1, userMeaning.CorrectCount);
    }

    [Fact]
    public void UserMeaning_RejectsMismatchedSourceLanguage()
    {
        var context = CreateVocabularyContext();
        var incompatiblePair = new UserLanguagePair(Guid.NewGuid(), Guid.NewGuid(), context.LanguagePair.TargetLanguageId);

        Assert.Throws<ArgumentException>(() => new UserMeaning(
            incompatiblePair,
            context.Translation,
            context.Sense,
            context.Lexeme,
            context.Word));
    }

    [Fact]
    public void Collection_CanBeCreatedWithoutTagsAndDeduplicatesOptionalTags()
    {
        var context = CreateVocabularyContext();
        var collection = new Collection(context.LanguagePair, "Travel", tags: ["A1"]);

        collection.AddTag(" a1 ");
        collection.AddTag("Nouns");

        Assert.Equal(CollectionKind.Custom, collection.Kind);
        Assert.Equal(["A1", "Nouns"], collection.Tags);
    }

    [Fact]
    public void CollectionItem_EnforcesLanguagePairIsolation()
    {
        var context = CreateVocabularyContext();
        var collection = new Collection(context.LanguagePair, "Travel");
        var userMeaning = new UserMeaning(
            context.LanguagePair,
            context.Translation,
            context.Sense,
            context.Lexeme,
            context.Word);
        var unrelatedPair = new UserLanguagePair(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var unrelatedCollection = new Collection(unrelatedPair, "Other");

        var item = new CollectionItem(collection, userMeaning);

        Assert.Equal(collection.Id, item.CollectionId);
        Assert.Throws<ArgumentException>(() => new CollectionItem(unrelatedCollection, userMeaning));
    }

    [Fact]
    public void RichDictionaryData_IsNotStoredOnUserMeaning()
    {
        var richDataTypes = new[]
        {
            typeof(WordForm),
            typeof(ExampleSentence),
            typeof(WordGrammarProfile),
            typeof(Pronunciation),
            typeof(LexicalRelation)
        };

        Assert.DoesNotContain(
            typeof(UserMeaning).GetProperties(),
            property => richDataTypes.Contains(property.PropertyType));
    }

    private static VocabularyContext CreateVocabularyContext()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var languagePair = new UserLanguagePair(Guid.NewGuid(), sourceLanguage.Id, targetLanguage.Id);
        var word = new Word("Haus", sourceLanguage.Id);
        var lexeme = word.AddLexeme(new PartOfSpeech("Noun", "noun").Id);
        var sense = lexeme.AddSense(definitionLanguageId: targetLanguage.Id, definitionText: "a dwelling");
        var translation = sense.AddTranslation(targetLanguage.Id, "Home");

        return new VocabularyContext(languagePair, word, lexeme, sense, translation);
    }

    private sealed record VocabularyContext(
        UserLanguagePair LanguagePair,
        Word Word,
        WordLexeme Lexeme,
        WordSense Sense,
        SenseTranslation Translation);
}
