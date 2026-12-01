using LexiLoop.Infrastructure.Persistence.Migrations;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryCapacityMigrationTests
{
    [Fact]
    public void CurrentModelChecksMatchTheProtectedDbmlAndScriptChangesOnlyConstraints()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model = db.GetService<IDesignTimeModel>().Model;
        var expected = new[] { "CK_dqo_versions", "CK_dqo_bounds", "CK_dqp_page", "CK_dqc_ordinal" };
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        string? dbml = null;
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Documents", "05_LexiLoop_Database_Schema.dbml");
            if (File.Exists(path)) { dbml = File.ReadAllText(path); break; }
            directory = directory.Parent;
        }
        Assert.NotNull(dbml);
        var checks = model.GetEntityTypes().SelectMany(entity => entity.GetCheckConstraints())
            .Where(check => expected.Contains(check.Name)).ToArray();
        Assert.Equal(4, checks.Length);
        Assert.All(checks, check => Assert.Contains("`" + check.Sql + "` [name: '" + check.Name + "']", dbml));
        var sql = db.GetService<IMigrator>().GenerateScript(
            "20261127194304_AddDictionaryQueryOperations", "20261128000532_ExpandDictionaryQueryCapacity");
        Assert.Equal(8, sql.Split("ALTER TABLE", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("CREATE TABLE", sql);
        Assert.DoesNotContain("DELETE", sql);
        Assert.DoesNotContain("UPDATE", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.Contains("INSERT INTO \"__EFMigrationsHistory\"", sql);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void CapacityMigrationChangesOnlyFourChecksWithoutDataOrStructureOperations()
    {
        var migration = new ExpandDictionaryQueryCapacity();
        Assert.Equal(8, migration.UpOperations.Count);
        Assert.Equal(8, migration.DownOperations.Count);
        Assert.Equal(4, migration.UpOperations.OfType<DropCheckConstraintOperation>().Count());
        var added = migration.UpOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.Equal(4, added.Count);
        Assert.Contains("limits-v3-r2", added["CK_dqo_versions"].Sql);
        Assert.Contains("BETWEEN 1 AND 5", added["CK_dqo_bounds"].Sql);
        Assert.Contains("BETWEEN 1 AND 17", added["CK_dqo_bounds"].Sql);
        Assert.Contains("BETWEEN 1 AND 16", added["CK_dqp_page"].Sql);
        Assert.Equal("ordinal BETWEEN 1 AND 64", added["CK_dqc_ordinal"].Sql);
        var restored = migration.DownOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.Equal("ordinal BETWEEN 1 AND 16", restored["CK_dqc_ordinal"].Sql);
        Assert.DoesNotContain("limits-v3-r2", restored["CK_dqo_versions"].Sql);
        Assert.All(migration.UpOperations.Concat(migration.DownOperations), item =>
            Assert.True(item is AddCheckConstraintOperation or DropCheckConstraintOperation));
    }
}

