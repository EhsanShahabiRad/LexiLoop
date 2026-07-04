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

        var userMeaning = new UserMeaning(
            context.LanguagePair,
            context.SenseTranslation,
            context.WordSense,
            context.Word);
        userMeaning.ChangeLearningStatus(LearningStatus.Learning);
        userMeaning.RecordReview(wasCorrect: true, DateTime.UtcNow);

        Assert.Equal(context.LanguagePair.Id, userMeaning.LanguagePairId);
        Assert.Equal(context.SenseTranslation.Id, userMeaning.SenseTranslationId);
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
    public void CollectionTags_NormalizedNamesPreventDuplicateLogicalTags()
    {
        var context = CreateVocabularyContext();

        var collection = new Collection(context.LanguagePair, "Travel", tags: ["A1"]);
        collection.AddTag(" a1 ");
        collection.AddTag("A1");
        collection.AddTag("Verbs");

        Assert.Equal(["A1", "Verbs"], collection.Tags);
        Assert.Equal(2, collection.CollectionTags.Count);
    }

    [Fact]
    public void CollectionItem_ConnectsCollectionToUserMeaning()
    {
        var context = CreateVocabularyContext();
        var collection = new Collection(context.LanguagePair, "Travel");
        var userMeaning = new UserMeaning(
            context.LanguagePair,
            context.SenseTranslation,
            context.WordSense,
            context.Word);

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

        var pastForm = word.AddForm("past", "ging", partOfSpeechId: verb.Id, tense: "past");
        var participle = word.AddForm("past_participle", "gegangen", partOfSpeechId: verb.Id);

        Assert.Equal(2, word.Forms.Count);
        Assert.Equal(word.Id, pastForm.WordId);
        Assert.Equal("ging", pastForm.FormText);
        Assert.Equal("ging", pastForm.NormalizedFormText);
        Assert.Equal("gegangen", participle.NormalizedFormText);
    }

    [Fact]
    public void WordSense_BelongsToWord()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var word = new Word("gehen", sourceLanguage.Id);
        var partOfSpeech = new PartOfSpeech("Verb", "verb");

        var sense = new WordSense(word, partOfSpeech.Id, definitionText: "movement on foot");

        Assert.Equal(word.Id, sense.WordId);
        sense.EnsureBelongsToWord(word);
    }

    [Fact]
    public void WordSense_RejectsMismatchedWordInvariant()
    {
        var sourceLanguage = new Language("de", "German", "Deutsch");
        var word = new Word("gehen", sourceLanguage.Id);
        var unrelatedWord = new Word("go", Guid.NewGuid());
        var partOfSpeech = new PartOfSpeech("Verb", "verb");
        var sense = new WordSense(word, partOfSpeech.Id);

        Assert.Throws<ArgumentException>(
            () => sense.EnsureBelongsToWord(unrelatedWord));
    }

    [Fact]
    public void SenseTranslation_BelongsToWordSenseAndTargetLanguage()
    {
        var context = CreateVocabularyContext();

        Assert.Equal(context.WordSense.Id, context.SenseTranslation.SenseId);
        Assert.Equal(context.LanguagePair.TargetLanguageId, context.SenseTranslation.TargetLanguageId);
        Assert.Equal("home", context.SenseTranslation.NormalizedTranslationText);
    }

    [Fact]
    public void WordSense_CanHaveExampleSentences()
    {
        var context = CreateVocabularyContext();

        var example = context.WordSense.AddExampleSentence(
            context.Word,
            "Ich gehe zur Schule.",
            context.SenseTranslation,
            translatedSentence: "I go to school.",
            difficultyLevel: "A1",
            note: "Simple present usage.");

        Assert.Single(context.WordSense.ExampleSentences);
        Assert.Equal(context.WordSense.Id, example.SenseId);
        Assert.Equal(context.SenseTranslation.Id, example.SenseTranslationId);
        Assert.Equal("Ich gehe zur Schule.", example.SourceSentence);
        Assert.Equal("I go to school.", example.TranslatedSentence);
        Assert.Equal("a1", example.DifficultyLevel);
        Assert.Equal("Simple present usage.", example.Note);
    }

    [Fact]
    public void GrammarProfiles_AreOptionalAndCanBeAddedWithoutOverwrite()
    {
        var word = new Word("Haus", Guid.NewGuid());

        Assert.Empty(word.GrammarProfiles);

        var nounProfile = word.AddGrammarProfile(
            article: "das",
            grammaticalGender: "neuter",
            pluralForm: "Haeuser",
            notes: "Noun metadata is shared dictionary data.");
        var verbProfile = word.AddGrammarProfile(
            auxiliaryVerb: "sein",
            isIrregular: true);

        Assert.Equal(2, word.GrammarProfiles.Count);
        Assert.Contains(nounProfile, word.GrammarProfiles);
        Assert.Contains(verbProfile, word.GrammarProfiles);
        Assert.Equal(word.Id, nounProfile.WordId);
        Assert.Equal("das", nounProfile.Article);
        Assert.Equal("Haeuser", nounProfile.PluralForm);
    }

    [Fact]
    public void GrammarProfile_RejectsSenseFromAnotherWord()
    {
        var word = new Word("Haus", Guid.NewGuid());
        var unrelatedWord = new Word("gehen", word.LanguageId);
        var unrelatedSense = new WordSense(unrelatedWord);

        Assert.Throws<ArgumentException>(() => word.AddGrammarProfile(unrelatedSense));
    }

    [Fact]
    public void RichDictionaryData_IsSharedAndNotStoredOnUserMeaning()
    {
        var richDataPropertyTypes = new[]
        {
            typeof(WordForm),
            typeof(ExampleSentence),
            typeof(WordGrammarProfile),
            typeof(Pronunciation)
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
        var sense = new WordSense(word, partOfSpeech.Id);
        var translation = new SenseTranslation(sense, targetLanguage.Id, "home");

        return new VocabularyContext(languagePair, word, sense, translation);
    }

    private sealed record VocabularyContext(
        UserLanguagePair LanguagePair,
        Word Word,
        WordSense WordSense,
        SenseTranslation SenseTranslation);
}
