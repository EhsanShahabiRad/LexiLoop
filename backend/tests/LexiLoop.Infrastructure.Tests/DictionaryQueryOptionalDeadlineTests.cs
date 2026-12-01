using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryOptionalDeadlineTests
{
    [Fact]
    public void MigrationChangesOnlyThreeRootChecksAndPreservesHistoricalTiming()
    {
        var migration = new ExtendDictionaryQueryOptionalDeadline();
        Assert.Equal(6, migration.UpOperations.Count);
        Assert.Equal(6, migration.DownOperations.Count);
        Assert.All(migration.UpOperations.Concat(migration.DownOperations), item =>
            Assert.True(item is AddCheckConstraintOperation or DropCheckConstraintOperation));
        var added = migration.UpOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.Equal(3, added.Count);
        Assert.All(added.Values, item => Assert.Equal("dictionary_query_operations", item.Table));
        Assert.Contains("limits-v3-r3", added["CK_dqo_versions"].Sql);
        Assert.Contains("BETWEEN 1 AND 5", added["CK_dqo_bounds"].Sql);
        Assert.Contains("BETWEEN 1 AND 17", added["CK_dqo_bounds"].Sql);
        Assert.Contains("THEN interval '600 seconds' ELSE interval '180 seconds'", added["CK_dqo_optional"].Sql);
        Assert.Contains("expires_at_utc", added["CK_dqo_optional"].Sql);
        var restored = migration.DownOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.DoesNotContain("limits-v3-r3", restored["CK_dqo_versions"].Sql);
        Assert.DoesNotContain("600 seconds", restored["CK_dqo_optional"].Sql);
    }

    [Fact]
    public void CurrentOptionalCheckMatchesDbmlAndTheSnapshotHasNoPendingChange()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model = db.GetService<IDesignTimeModel>().Model;
        var checks = model.FindEntityType(typeof(DictionaryQueryOperation))!.GetCheckConstraints()
            .Where(check => check.Name is "CK_dqo_versions" or "CK_dqo_bounds" or "CK_dqo_optional").ToArray();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        string? dbml = null;
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Documents", "05_LexiLoop_Database_Schema.dbml");
            if (File.Exists(path)) { dbml = File.ReadAllText(path); break; }
            directory = directory.Parent;
        }
        Assert.NotNull(dbml);
        Assert.Equal(3, checks.Length);
        Assert.All(checks, check => Assert.Contains("`" + check.Sql + "` [name: '" + check.Name + "']", dbml));
        var sql = db.GetService<IMigrator>().GenerateScript(
            "20261128000532_ExpandDictionaryQueryCapacity", "20261128003519_ExtendDictionaryQueryOptionalDeadline");
        Assert.Equal(6, sql.Split("ALTER TABLE", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("CREATE TABLE", sql);
        Assert.DoesNotContain("DELETE", sql);
        Assert.DoesNotContain("UPDATE", sql);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [DictionaryPostgresFact]
    public async Task PostgreSqlKeepsThe600AndHistorical180DeadlinesVersionBound()
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await using var db = database.Open();
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var now = DateTime.UtcNow;
        var root = new DictionaryQueryOperation("go", english, german, english, Guid.NewGuid(), "{}", now, now);
        root.PublishMember(now);
        root.AcceptPage(1, true, 1, now);
        root.MarkCoreReady(now);
        root.RequestOptional(now);
        db.DictionaryQueryOperations.Add(root);
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET optional_deadline_at_utc=optional_requested_at_utc+interval '601 seconds'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        var legacy = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET limits_version='lexiloop-ai-query-operation-limits-v3-r2'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, legacy.SqlState);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET limits_version='lexiloop-ai-query-operation-limits-v3-r2', expires_at_utc=requested_at_utc+interval '900 seconds', optional_deadline_at_utc=optional_requested_at_utc+interval '180 seconds'");
        var stored = await db.DictionaryQueryOperations.AsNoTracking().SingleAsync();
        Assert.Equal(DictionaryQueryCapacity.PreviousLimitsVersion, stored.LimitsVersion);
        Assert.Equal(TimeSpan.FromSeconds(180), stored.OptionalDeadlineAtUtc - stored.OptionalRequestedAtUtc);
    }
}

