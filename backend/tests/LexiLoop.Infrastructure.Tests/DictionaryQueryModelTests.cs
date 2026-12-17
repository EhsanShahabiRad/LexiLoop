using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryModelTests
{
    [Fact]
    public void ExactApprovedOperationalSchemaIsMappedWithoutSeedsOrShadowState()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model = db.GetService<IDesignTimeModel>().Model;
        AssertEntity<DictionaryQueryOperation>(model, "dictionary_query_operations", 28, 4, 3, 11);
        AssertEntity<DictionaryQueryPage>(model, "dictionary_query_pages", 13, 2, 2, 6);
        AssertEntity<DictionaryQueryCandidate>(model, "dictionary_query_candidates", 15, 7, 3, 8);
        AssertEntity<DictionaryQueryJob>(model, "dictionary_query_jobs", 19, 6, 6, 9);
        AssertEntity<DictionaryQueryAttempt>(model, "dictionary_query_attempts", 21, 3, 2, 9);
        AssertEntity<DictionaryQueryResult>(model, "dictionary_query_results", 6, 3, 2, 1);
        Assert.Equal(31, model.GetEntityTypes().Count());
        Assert.Equal(408, model.GetEntityTypes().Sum(entity => entity.GetProperties().Count()));
        Assert.Equal(84, model.GetEntityTypes().Sum(entity => entity.GetForeignKeys().Count()));
        Assert.Equal(94, model.GetEntityTypes().Sum(entity =>
            entity.GetIndexes().Count() + entity.GetKeys().Count(key => !key.IsPrimaryKey())));
        Assert.Equal(85, model.GetEntityTypes().Sum(entity => entity.GetCheckConstraints().Count()));
        Assert.Equal(13, model.GetEntityTypes().Sum(entity => entity.GetIndexes().Count(index => index.GetFilter() is not null)));
        var operational = model.GetEntityTypes().Where(entity => entity.GetTableName()!.StartsWith("dictionary_query_")).ToArray();
        Assert.Equal(3, operational.Sum(entity => entity.GetKeys().Count(key => !key.IsPrimaryKey())));
        Assert.Equal(5, operational.Sum(entity => entity.GetForeignKeys().Count(key => key.Properties.Count == 2)));
        Assert.Equal(2, operational.Sum(entity => entity.GetForeignKeys().Count(key => key.DeleteBehavior == DeleteBehavior.SetNull)));
        Assert.All(operational.SelectMany(entity => entity.GetForeignKeys()), key =>
            Assert.Contains(key.DeleteBehavior, new[] { DeleteBehavior.Restrict, DeleteBehavior.SetNull }));
        Assert.All(operational.SelectMany(entity => entity.GetProperties()), property =>
            Assert.False(property.IsShadowProperty()));
    }

    private static void AssertEntity<TEntity>(IModel model, string table, int columns, int indexes, int foreignKeys, int checks)
    {
        var entity = model.FindEntityType(typeof(TEntity))!;
        Assert.Equal(table, entity.GetTableName());
        Assert.Equal(columns, entity.GetProperties().Count());
        Assert.Equal(indexes, entity.GetIndexes().Count() + entity.GetKeys().Count(key => !key.IsPrimaryKey()));
        Assert.Equal(foreignKeys, entity.GetForeignKeys().Count());
        Assert.Equal(checks, entity.GetCheckConstraints().Count());
        Assert.Empty(entity.GetSeedData());
        Assert.Equal(ValueGenerated.Never, entity.FindProperty("Id")!.ValueGenerated);
        Assert.Null(entity.FindProperty("UserId"));
        Assert.Null(entity.FindProperty("LeaseToken"));
        Assert.Null(entity.FindProperty("RawResponse"));
        Assert.Null(entity.FindProperty("Prompt"));
    }
}
