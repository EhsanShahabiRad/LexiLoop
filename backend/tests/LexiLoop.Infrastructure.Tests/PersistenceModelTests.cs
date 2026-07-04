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
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(DictionarySource)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(DictionaryImportBatch)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Word)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(WordSense)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(SenseTranslation)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(WordForm)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(WordGrammarProfile)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(PartOfSpeech)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(ExampleSentence)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Pronunciation)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(UserMeaning)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Collection)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(CollectionTag)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(CollectionItem)));
    }

    [Fact]
    public void DbContext_DoesNotMapLegacyMeaningTable()
    {
        using var dbContext = CreateDbContext();

        Assert.DoesNotContain(
            dbContext.Model.GetEntityTypes(),
            entityType => string.Equals(entityType.GetTableName(), "meanings", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DbContext_MapsCurrentDbmlTablesOnly()
    {
        using var dbContext = CreateDbContext();

        var mappedTables = dbContext.Model.GetEntityTypes()
            .Select(entityType => entityType.GetTableName())
            .Where(tableName => tableName is not null)
            .Select(tableName => tableName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var expectedTables = new[]
        {
            "users",
            "languages",
            "user_language_pairs",
            "dictionary_sources",
            "dictionary_import_batches",
            "parts_of_speech",
            "words",
            "word_senses",
            "sense_translations",
            "word_forms",
            "example_sentences",
            "word_grammar_profiles",
            "pronunciations",
            "user_meanings",
            "collections",
            "collection_tags",
            "collection_items"
        };

        foreach (var expectedTable in expectedTables)
        {
            Assert.Contains(expectedTable, mappedTables);
        }

        Assert.True(mappedTables.SetEquals(expectedTables));
        Assert.DoesNotContain("meanings", mappedTables);
        Assert.DoesNotContain("audio_assets", mappedTables);
        Assert.DoesNotContain("playback_sessions", mappedTables);
    }

    [Fact]
    public void DbContext_MapsWordGrammarProfilesAsOneToMany()
    {
        using var dbContext = CreateDbContext();

        var wordEntity = dbContext.Model.FindEntityType(typeof(Word));

        Assert.NotNull(wordEntity);

        var navigation = wordEntity.FindNavigation(nameof(Word.GrammarProfiles));

        Assert.NotNull(navigation);
        Assert.True(navigation.IsCollection);
        Assert.Equal(typeof(WordGrammarProfile), navigation.TargetEntityType.ClrType);
    }

    [Fact]
    public void DbContext_ConfiguresExpectedUniqueIndexes()
    {
        using var dbContext = CreateDbContext();

        AssertUniqueIndex<Language>(dbContext, nameof(Language.Code));
        AssertUniqueIndex<PartOfSpeech>(dbContext, nameof(PartOfSpeech.Code));
        AssertNoUniqueIndex<PartOfSpeech>(dbContext, nameof(PartOfSpeech.Name));
        AssertUniqueIndex<DictionarySource>(dbContext, nameof(DictionarySource.Name), nameof(DictionarySource.Version));
        AssertUniqueIndex<Word>(dbContext, nameof(Word.LanguageId), nameof(Word.NormalizedText));
        AssertUniqueIndexWithFilter<WordSense>(
            dbContext,
            "source_id IS NOT NULL AND source_entry_id IS NOT NULL AND source_sense_id IS NOT NULL",
            nameof(WordSense.SourceId),
            nameof(WordSense.SourceEntryId),
            nameof(WordSense.SourceSenseId));
        AssertUniqueIndex<SenseTranslation>(
            dbContext,
            nameof(SenseTranslation.SenseId),
            nameof(SenseTranslation.TargetLanguageId),
            nameof(SenseTranslation.NormalizedTranslationText));
        AssertUniqueIndex<UserMeaning>(dbContext, nameof(UserMeaning.LanguagePairId), nameof(UserMeaning.SenseTranslationId));
        AssertUniqueIndex<Collection>(dbContext, nameof(Collection.LanguagePairId), nameof(Collection.NormalizedName));
        AssertUniqueIndex<CollectionTag>(
            dbContext,
            nameof(CollectionTag.CollectionId),
            nameof(CollectionTag.NormalizedName));
        AssertUniqueIndex<CollectionItem>(dbContext, nameof(CollectionItem.CollectionId), nameof(CollectionItem.UserMeaningId));
    }

    [Fact]
    public void DbContext_ConfiguresExpectedNonUniqueDictionaryImportIndexes()
    {
        using var dbContext = CreateDbContext();

        AssertNonUniqueIndex<WordForm>(
            dbContext,
            nameof(WordForm.WordId),
            nameof(WordForm.NormalizedFormText));
        AssertNonUniqueIndex<WordForm>(
            dbContext,
            nameof(WordForm.WordId),
            nameof(WordForm.SenseId));
        AssertNonUniqueIndex<WordForm>(
            dbContext,
            nameof(WordForm.WordId),
            nameof(WordForm.FormType),
            nameof(WordForm.NormalizedFormText));
        AssertNonUniqueIndex<ExampleSentence>(
            dbContext,
            nameof(ExampleSentence.SenseId),
            nameof(ExampleSentence.NormalizedSourceSentence),
            nameof(ExampleSentence.TargetLanguageId));
        AssertNoUniqueIndex<ExampleSentence>(
            dbContext,
            nameof(ExampleSentence.SenseId),
            nameof(ExampleSentence.NormalizedSourceSentence),
            nameof(ExampleSentence.TargetLanguageId));
        AssertNoUniqueIndex<WordForm>(
            dbContext,
            nameof(WordForm.WordId),
            nameof(WordForm.FormType),
            nameof(WordForm.NormalizedFormText));
        AssertNonUniqueIndex<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.WordId));
        AssertNoUniqueIndex<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.WordId));
        AssertNonUniqueIndex<WordGrammarProfile>(
            dbContext,
            nameof(WordGrammarProfile.WordId),
            nameof(WordGrammarProfile.SenseId));
        AssertNonUniqueIndex<WordGrammarProfile>(
            dbContext,
            nameof(WordGrammarProfile.WordId),
            nameof(WordGrammarProfile.PartOfSpeechId));
    }

    [Fact]
    public void DbContext_MapsRichDictionaryColumns()
    {
        using var dbContext = CreateDbContext();

        AssertColumn<WordForm>(dbContext, nameof(WordForm.FormType), "form_type");
        AssertColumn<WordForm>(dbContext, nameof(WordForm.NormalizedFormText), "normalized_form_text");
        AssertColumn<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.FeaturesJson), "features_json");
        AssertColumn<Collection>(dbContext, nameof(Collection.NormalizedName), "normalized_name");
        AssertColumn<WordSense>(dbContext, nameof(WordSense.DefinitionText), "definition_text");
        AssertColumn<SenseTranslation>(dbContext, nameof(SenseTranslation.TranslationText), "translation_text");
        AssertColumn<ExampleSentence>(dbContext, nameof(ExampleSentence.SourceSentence), "source_sentence");
        AssertColumn<ExampleSentence>(dbContext, nameof(ExampleSentence.TranslatedSentence), "translated_sentence");
        AssertColumn<UserMeaning>(dbContext, nameof(UserMeaning.SenseTranslationId), "sense_translation_id");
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

    private static void AssertUniqueIndexWithFilter<TEntity>(
        DbContext dbContext,
        string expectedFilter,
        params string[] propertyNames)
    {
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity));

        Assert.NotNull(entityType);

        var hasUniqueIndex = entityType.GetIndexes()
            .Any(index =>
                index.IsUnique
                && string.Equals(index.GetFilter(), expectedFilter, StringComparison.Ordinal)
                && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));

        Assert.True(hasUniqueIndex);
    }

    private static void AssertNonUniqueIndex<TEntity>(DbContext dbContext, params string[] propertyNames)
    {
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity));

        Assert.NotNull(entityType);

        var hasNonUniqueIndex = entityType.GetIndexes()
            .Any(index =>
                !index.IsUnique
                && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));

        Assert.True(hasNonUniqueIndex);
    }

    private static void AssertNoUniqueIndex<TEntity>(DbContext dbContext, params string[] propertyNames)
    {
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity));

        Assert.NotNull(entityType);

        var hasUniqueIndex = entityType.GetIndexes()
            .Any(index =>
                index.IsUnique
                && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));

        Assert.False(hasUniqueIndex);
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
