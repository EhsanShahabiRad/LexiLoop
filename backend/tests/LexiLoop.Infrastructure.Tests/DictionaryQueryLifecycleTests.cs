using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryLifecycleTests
{
    [Fact]
    public void AdditiveMigrationChangesFourChecksAndRestoresExactR3Policy()
    {
        var migration = new ExtendDictionaryQueryLifecycle();
        Assert.Equal(8, migration.UpOperations.Count);
        Assert.Equal(8, migration.DownOperations.Count);
        Assert.All(migration.UpOperations.Concat(migration.DownOperations), item =>
            Assert.True(item is AddCheckConstraintOperation or DropCheckConstraintOperation));
        var current = migration.UpOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.Equal(4, current.Count);
        Assert.All(current.Values, item => Assert.Equal("dictionary_query_operations", item.Table));
        Assert.Contains("limits-v3-r4", current["CK_dqo_versions"].Sql);
        Assert.Contains("THEN interval '4800 seconds' ELSE interval '900 seconds'", current["CK_dqo_times"].Sql);
        Assert.Contains("THEN interval '2400 seconds'", current["CK_dqo_optional"].Sql);
        Assert.Contains("THEN interval '600 seconds' ELSE interval '180 seconds'", current["CK_dqo_optional"].Sql);
        var previous = new ExtendDictionaryQueryOptionalDeadline().UpOperations
            .OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        var restored = migration.DownOperations.OfType<AddCheckConstraintOperation>().ToDictionary(item => item.Name);
        Assert.All(previous, item => Assert.Equal(item.Value.Sql, restored[item.Key].Sql));
        Assert.DoesNotContain("4800", restored["CK_dqo_times"].Sql);
        Assert.DoesNotContain("limits-v3-r4", restored["CK_dqo_versions"].Sql);
    }

    [Fact]
    public void CurrentModelMatchesAllFourDbmlChecksWithoutPendingModelChanges()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var checks = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(DictionaryQueryOperation))!
            .GetCheckConstraints().Where(item => item.Name is "CK_dqo_versions" or "CK_dqo_bounds"
                or "CK_dqo_times" or "CK_dqo_optional").ToArray();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        string? dbml = null;
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Documents", "05_LexiLoop_Database_Schema.dbml");
            if (File.Exists(path)) { dbml = File.ReadAllText(path); break; }
            directory = directory.Parent;
        }
        Assert.NotNull(dbml);
        Assert.Equal(4, checks.Length);
        Assert.All(checks, check => Assert.Contains("`" + check.Sql + "` [name: '" + check.Name + "']", dbml));
        var script = db.GetService<IMigrator>().GenerateScript(
            "20261128003519_ExtendDictionaryQueryOptionalDeadline", "20261128012850_ExtendDictionaryQueryLifecycle");
        Assert.Equal(8, script.Split("ALTER TABLE", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("CREATE TABLE", script);
        Assert.DoesNotContain("UPDATE", script);
        Assert.DoesNotContain("DELETE", script);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData(33)]
    [InlineData(64)]
    public void WholeAllowedWorkloadFitsFiniteCurrentThroughputWindows(int owners)
    {
        var pages = (owners + 3) / 4;
        var coreJobs = pages + owners * 3;
        var optionalJobs = owners * 3;
        var totalJobs = coreJobs + optionalJobs;
        int Minimum(int calls) => ((calls - 1) / 20) * 60;
        Assert.True(totalJobs <= DictionaryQueryCapacity.MaximumRetainedJobs);
        Assert.True(totalJobs * 3 <= DictionaryQueryCapacity.MaximumRetainedAttempts);
        Assert.True(Minimum(coreJobs * 3) < DictionaryQueryCapacity.FullCoreDeadlineSeconds);
        Assert.True(Minimum(optionalJobs * 3) < DictionaryQueryCapacity.OptionalBundleSeconds);
        Assert.True(Minimum(totalJobs * 3) < DictionaryQueryCapacity.RootLifetimeSeconds);
        Assert.Equal(2400, DictionaryQueryCapacity.FullCoreDeadlineSeconds);
        Assert.Equal(2400, DictionaryQueryCapacity.OptionalBundleSeconds);
        Assert.Equal(4800, DictionaryQueryCapacity.RootLifetimeSeconds);
        if (owners == 64)
        {
            Assert.Equal(400, totalJobs);
            Assert.Equal(2340, Minimum(totalJobs * 2));
            Assert.Equal(3540, Minimum(totalJobs * 3));
            Assert.Equal(1860, Minimum(coreJobs * 3));
            Assert.Equal(1680, Minimum(optionalJobs * 3));
        }
    }

    [Fact]
    public async Task FullSixtyFourOwnerSuccessEnvelopeKeepsTheSamePhysicalQuota()
    {
        var clock = new OpenAiDictionaryTestRig.TestClock();
        var start = clock.GetUtcNow();
        var limiter = new OpenAiDictionaryCallLimiter(clock);
        var calls = 0;
        for (var job = 0; job < DictionaryQueryCapacity.MaximumRetainedJobs; job++)
        {
            if (job > 0 && job % 10 == 0) clock.Advance(60);
            using var rig = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
            await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
            Assert.Equal(2, rig.Calls.Count);
            Assert.Single(rig.Calls, call => call.IsCount);
            calls += rig.Calls.Count;
        }
        Assert.Equal(800, calls);
        Assert.Equal(TimeSpan.FromSeconds(2340), clock.GetUtcNow() - start);
        Assert.True(clock.GetUtcNow() - start < TimeSpan.FromSeconds(DictionaryQueryCapacity.RootLifetimeSeconds));
    }

    [DictionaryPostgresFact]
    public async Task PostgreSqlKeepsEveryHistoricalClockAndRejectsCurrentClockForgery()
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await using var db = database.Open();
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var now = DateTime.UtcNow;
        var root = new DictionaryQueryOperation("take", english, german, english, Guid.NewGuid(), "{}", now, now);
        root.PublishMember(now);
        root.AcceptPage(1, true, 1, now);
        root.MarkCoreReady(now);
        root.RequestOptional(now);
        db.DictionaryQueryOperations.Add(root);
        await db.SaveChangesAsync();
        Assert.Equal(now.AddSeconds(4800), root.ExpiresAtUtc);
        Assert.Equal(now.AddSeconds(2400), root.OptionalDeadlineAtUtc);
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET expires_at_utc=requested_at_utc+interval '900 seconds'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        foreach (var policy in new[]
        {
            DictionaryQueryCapacity.LegacyLimitsVersion,
            DictionaryQueryCapacity.PreviousLimitsVersion,
            DictionaryQueryCapacity.PriorOptionalLimitsVersion
        })
        {
            var seconds = policy == DictionaryQueryCapacity.PriorOptionalLimitsVersion ? 600 : 180;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dictionary_query_operations SET limits_version={policy}, expires_at_utc=requested_at_utc+interval '900 seconds', optional_deadline_at_utc=optional_requested_at_utc+{seconds}*interval '1 second'");
            var stored = await db.DictionaryQueryOperations.AsNoTracking().SingleAsync();
            Assert.Equal(policy, stored.LimitsVersion);
            Assert.Equal(TimeSpan.FromSeconds(900), stored.ExpiresAtUtc - stored.RequestedAtUtc);
            Assert.Equal(TimeSpan.FromSeconds(seconds), stored.OptionalDeadlineAtUtc - stored.OptionalRequestedAtUtc);
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "UPDATE dictionary_query_operations SET optional_deadline_at_utc=optional_deadline_at_utc+interval '1 second'"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
        }
    }
}

