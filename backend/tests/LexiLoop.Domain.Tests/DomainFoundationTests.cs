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
        var userId = Guid.NewGuid();
        var languageId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new UserLanguagePair(userId, languageId, languageId));
    }

    [Fact]
    public void Word_NormalizedTextIsGeneratedAndRequired()
    {
        var word = new Word("  Haus  ", Guid.NewGuid());

        Assert.Equal("Haus", word.Text);
        Assert.Equal("haus", word.NormalizedText);
        Assert.Throws<ArgumentException>(() => new Word(" ", Guid.NewGuid()));
    }

    [Fact]
    public void UserMeaning_BelongsToLanguagePairAndStoresLearningState()
    {
        var context = CreateVocabularyContext();

        var userMeaning = new UserMeaning(context.LanguagePair, context.Meaning);
        userMeaning.ChangeLearningStatus(LearningStatus.Learning);
        userMeaning.RecordReview(wasCorrect: true, DateTime.UtcNow);

        Assert.Equal(context.LanguagePair.Id, userMeaning.LanguagePairId);
        Assert.Equal(context.Meaning.Id, userMeaning.MeaningId);
        Assert.Equal(LearningStatus.Learning, userMeaning.LearningStatus);
        Assert.Equal(1, userMeaning.ReviewCount);
        Assert.Equal(1, userMeaning.CorrectCount);
        Assert.Equal(0, userMeaning.IncorrectCount);
    }

    [Fact]
    public void Collection_CanBeCreatedWithoutTags()
    {
        var context = CreateVocabularyContext();

        var collection = new Collection(context.LanguagePair, "Travel");

        Assert.Equal(context.LanguagePair.Id, collection.LanguagePairId);
        Assert.Empty(collection.Tags);
        Assert.Equal(CollectionKind.Custom, collection.Kind);
    }

    [Fact]
    public void Collection_CanHaveOptionalTags()
    {
        var context = CreateVocabularyContext();

        var collection = new Collection(context.LanguagePair, "Travel", tags: ["A1", "Nouns"]);
        collection.AddTag("daily");

        Assert.Equal(["A1", "Nouns", "daily"], collection.Tags);
    }

    [Fact]
    public void CollectionItem_ConnectsCollectionToUserMeaning()
    {
        var context = CreateVocabularyContext();
        var collection = new Collection(context.LanguagePair, "Travel");
        var userMeaning = new UserMeaning(context.LanguagePair, context.Meaning);

        var item = new CollectionItem(collection, userMeaning);

        Assert.Equal(collection.Id, item.CollectionId);
        Assert.Equal(userMeaning.Id, item.UserMeaningId);
    }

    [Fact]
    public void CollectionItem_DoesNotStoreLearningState()
    {
        var learningStateProperties = typeof(CollectionItem)
            .GetProperties()
            .Where(property =>
                property.Name.Contains("Learning", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("Review", StringComparison.OrdinalIgnoreCase)
                || property.PropertyType == typeof(LearningStatus))
            .ToArray();

        Assert.Empty(learningStateProperties);
    }

    [Fact]
    public void Word_CanHaveWordForms()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var word = new Word("gehen", sourceLanguage.Id);
        var verb = new PartOfSpeech("Verb", "verb");

        var pastForm = word.AddForm("past", "ging", verb.Id, tense: "past");
        var participle = word.AddForm("past_participle", "gegangen", verb.Id);

        Assert.Equal(2, word.Forms.Count);
        Assert.Equal(word.Id, pastForm.WordId);
        Assert.Equal("ging", pastForm.FormText);
        Assert.Equal("ging", pastForm.NormalizedForm);
        Assert.Equal("gegangen", participle.NormalizedForm);
    }

    [Fact]
    public void Meaning_SourceLanguageMatchesWordLanguageOnCreation()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("en", "English", "English");
        var word = new Word("gehen", sourceLanguage.Id);
        var partOfSpeech = new PartOfSpeech("Verb", "verb");

        var meaning = new Meaning(word, partOfSpeech.Id, "to go", targetLanguage.Id);

        Assert.Equal(word.LanguageId, meaning.SourceLanguageId);
        meaning.EnsureSourceLanguageMatches(word);
    }

    [Fact]
    public void Meaning_RejectsMismatchedSourceLanguageInvariant()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("fa", "Persian", "Persian");
        var word = new Word("gehen", sourceLanguage.Id);
        var unrelatedWord = new Word("go", targetLanguage.Id);
        var partOfSpeech = new PartOfSpeech("Verb", "verb");
        var meaning = new Meaning(word, partOfSpeech.Id, "to go", targetLanguage.Id);

        Assert.Throws<ArgumentException>(
            () => meaning.EnsureSourceLanguageMatches(unrelatedWord));
    }

    [Fact]
    public void Meaning_CanHaveExampleSentences()
    {
        var context = CreateVocabularyContext();

        var example = context.Meaning.AddExampleSentence(
            "Ich gehe zur Schule.",
            "I go to school.",
            difficultyLevel: "A1",
            note: "Simple present usage.");

        Assert.Single(context.Meaning.ExampleSentences);
        Assert.Equal(context.Meaning.Id, example.MeaningId);
        Assert.Equal("Ich gehe zur Schule.", example.SourceSentence);
        Assert.Equal("I go to school.", example.TranslatedSentence);
        Assert.Equal("a1", example.DifficultyLevel);
        Assert.Equal("Simple present usage.", example.Note);
    }

    [Fact]
    public void GrammarProfile_IsOptional()
    {
        var word = new Word("Haus", Guid.NewGuid());

        Assert.Null(word.GrammarProfile);

        var grammarProfile = word.SetGrammarProfile(
            article: "das",
            gender: "neuter",
            pluralForm: "Haeuser",
            grammarNote: "Noun metadata is shared dictionary data.");

        Assert.Same(grammarProfile, word.GrammarProfile);
        Assert.Equal(word.Id, grammarProfile.WordId);
        Assert.Equal("das", grammarProfile.Article);
        Assert.Equal("Haeuser", grammarProfile.PluralForm);
    }

    [Fact]
    public void RichDictionaryData_IsSharedAndNotStoredOnUserMeaning()
    {
        var richDataPropertyTypes = new[]
        {
            typeof(WordForm),
            typeof(ExampleSentence),
            typeof(WordGrammarProfile)
        };

        var userMeaningRichDataProperties = typeof(UserMeaning)
            .GetProperties()
            .Where(property => richDataPropertyTypes.Contains(property.PropertyType))
            .ToArray();

        Assert.Empty(userMeaningRichDataProperties);
    }

    private static VocabularyContext CreateVocabularyContext()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var targetLanguage = new Language("fa", "Persian", "Persian");
        var languagePair = new UserLanguagePair(Guid.NewGuid(), sourceLanguage.Id, targetLanguage.Id);
        var word = new Word("Haus", sourceLanguage.Id);
        var partOfSpeech = new PartOfSpeech("Noun", "noun");
        var meaning = new Meaning(word, partOfSpeech.Id, "home", targetLanguage.Id);

        return new VocabularyContext(languagePair, meaning);
    }

    private sealed record VocabularyContext(UserLanguagePair LanguagePair, Meaning Meaning);
}
