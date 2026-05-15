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
