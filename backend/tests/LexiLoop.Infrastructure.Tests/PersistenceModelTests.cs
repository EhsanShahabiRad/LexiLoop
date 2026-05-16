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
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(PartOfSpeech)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Meaning)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(UserMeaning)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(Collection)));
        Assert.NotNull(dbContext.Model.FindEntityType(typeof(CollectionItem)));
    }

    [Fact]
    public void DbContext_ConfiguresExpectedUniqueIndexes()
    {
        using var dbContext = CreateDbContext();

        AssertUniqueIndex<Language>(dbContext, nameof(Language.Code));
        AssertUniqueIndex<Word>(dbContext, nameof(Word.LanguageId), nameof(Word.NormalizedText));
        AssertUniqueIndex<Meaning>(
            dbContext,
            nameof(Meaning.WordId),
            nameof(Meaning.TargetLanguageId),
            nameof(Meaning.NormalizedMeaning),
            nameof(Meaning.PartOfSpeechId));
        AssertUniqueIndex<UserMeaning>(dbContext, nameof(UserMeaning.LanguagePairId), nameof(UserMeaning.MeaningId));
        AssertUniqueIndex<Collection>(dbContext, nameof(Collection.LanguagePairId), nameof(Collection.Name));
        AssertUniqueIndex<CollectionItem>(dbContext, nameof(CollectionItem.CollectionId), nameof(CollectionItem.UserMeaningId));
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
        Assert.Equal(4, partOfSpeechSeedCount);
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
}
