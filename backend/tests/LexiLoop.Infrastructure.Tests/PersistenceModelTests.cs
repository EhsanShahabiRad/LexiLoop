using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class PersistenceModelTests
{
    [Fact]
    public void DbContext_MapsCoreDomainEntities()
    {
        using var dbContext = CreateDbContext();

        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Language)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(UserLanguagePair)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Word)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(WordForm)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(WordGrammarProfile)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(PartOfSpeech)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Meaning)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(ExampleSentence)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(UserMeaning)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Collection)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(CollectionTag)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(CollectionItem)));
    }

    [Fact]
    public void DbContext_ConfiguresExpectedUniqueIndexes()
    {
        using var dbContext = CreateDbContext();

        AssertUniqueIndex<Language>(dbContext, nameof(Language.Code));
        AssertUniqueIndex<Word>(dbContext, nameof(Word.LanguageId), nameof(Word.NormalizedText));
        AssertUniqueIndex<WordForm>(
            dbContext,
            nameof(WordForm.WordId),
            nameof(WordForm.FormType),
            nameof(WordForm.NormalizedForm),
            nameof(WordForm.Tense),
            nameof(WordForm.Mood),
            nameof(WordForm.GrammaticalPerson),
            nameof(WordForm.GrammaticalNumber),
            nameof(WordForm.GrammaticalCase),
            nameof(WordForm.Gender));
        AssertUniqueIndex<WordGrammarProfile>(
            dbContext,
            nameof(WordGrammarProfile.WordId),
            nameof(WordGrammarProfile.PartOfSpeechId));
        AssertUniqueIndex<Meaning>(
            dbContext,
            nameof(Meaning.WordId),
            nameof(Meaning.TargetLanguageId),
            nameof(Meaning.NormalizedMeaning),
            nameof(Meaning.PartOfSpeechId));
        AssertUniqueIndex<UserMeaning>(dbContext, nameof(UserMeaning.LanguagePairId), nameof(UserMeaning.MeaningId));
        AssertUniqueIndex<Collection>(dbContext, nameof(Collection.LanguagePairId), nameof(Collection.Name));
        AssertUniqueIndex<CollectionTag>(
            dbContext,
            nameof(CollectionTag.CollectionId),
            nameof(CollectionTag.NormalizedName));
        AssertUniqueIndex<CollectionItem>(dbContext, nameof(CollectionItem.CollectionId), nameof(CollectionItem.UserMeaningId));
    }

    [Fact]
    public void DbContext_MapsRichDictionaryColumns()
    {
        using var dbContext = CreateDbContext();

        AssertColumn<WordForm>(dbContext, nameof(WordForm.FormType), "form_type");
        AssertColumn<WordForm>(dbContext, nameof(WordForm.NormalizedForm), "normalized_form");
        AssertColumn<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.GrammarNote), "grammar_note");
        Assert.Null(dbContext.Model.FindEntityType(typeof(Meaning))!
            .FindProperty(nameof(Meaning.SourceLanguageId)));
        AssertColumn<ExampleSentence>(dbContext, nameof(ExampleSentence.SourceSentence), "source_sentence");
        AssertColumn<ExampleSentence>(dbContext, nameof(ExampleSentence.TranslatedSentence), "translated_sentence");
    }

    [Fact]
    public void DbContext_SeedsLanguagesAndPartsOfSpeech()
    {
        using var dbContext = CreateDbContext();
        var designTimeModel = dbContext.GetService<IDesignTimeModel>().Model;

        var languageSeedCount = designTimeModel.FindEntityType(typeof(Language))!
            .GetSeedData()
            .Count();
        var partOfSpeechSeedCount = designTimeModel.FindEntityType(typeof(PartOfSpeech))!
            .GetSeedData()
            .Count();

        Assert.Equal(3, languageSeedCount);
        Assert.Equal(5, partOfSpeechSeedCount);
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql("Host=localhost;Database=lexiloop_model_test;Username=test;Password=test")
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static void AssertUniqueIndex<TEntity>(DbContext dbContext, params string[] propertyNames)
    {
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity));

        Assert.NotNull(entityType);

        var hasUniqueIndex = entityType.GetIndexes()
            .Any(index =>
                index.IsUnique
                && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));

        Assert.True(hasUniqueIndex);
    }

    private static void AssertColumn<TEntity>(DbContext dbContext, string propertyName, string columnName)
    {
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity));

        Assert.NotNull(entityType);

        var property = entityType.FindProperty(propertyName);

        Assert.NotNull(property);
        Assert.Equal(columnName, property.GetColumnName());
    }
}
