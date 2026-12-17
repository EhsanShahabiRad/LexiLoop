using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class CollectionSavePostgresFactAttribute : FactAttribute
{
    public CollectionSavePostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_COLLECTION_SAVE_POSTGRES") != "1")
            Skip = "Requires the isolated loopback test cluster on port 55480 and an explicitly supplied data-directory guard.";
    }
}

public sealed class UserVocabularyCollectionPostgresTests
{
    [CollectionSavePostgresFact]
    public async Task ConcurrentDestinationsAreIdempotentAndMembershipFailureRollsBackTheWholeSave()
    {
        var expectedDirectory = Environment.GetEnvironmentVariable("LEXILOOP_COLLECTION_SAVE_PGDATA");
        Assert.False(string.IsNullOrWhiteSpace(expectedDirectory));
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = 55480, Username = "lexiloop_test", Database = "postgres", Pooling = false
        };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await using (var guard = new NpgsqlCommand("SELECT current_user, current_setting('port'), current_setting('data_directory')", admin))
        await using (var reader = await guard.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("lexiloop_test", reader.GetString(0));
            Assert.Equal("55480", reader.GetString(1));
            Assert.Equal(Path.GetFullPath(expectedDirectory!).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(reader.GetString(2)).TrimEnd(Path.DirectorySeparatorChar), ignoreCase: true);
        }
        var database = "lexiloop_card_save_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {database}", admin))
            await create.ExecuteNonQueryAsync();
        settings.Database = database;
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(settings.ConnectionString).Options;
        await using var db = new LexiLoopDbContext(options);
        await db.Database.MigrateAsync();
        var user = new User("card-save-test", "card-save@example.test");
        var german = await db.Languages.SingleAsync(l => l.Code == "de");
        var english = await db.Languages.SingleAsync(l => l.Code == "en");
        var verb = await db.PartsOfSpeech.SingleAsync(p => p.Code == "verb");
        var pair = new UserLanguagePair(user.Id, german.Id, english.Id);
        var travel = new Collection(pair, "Travel");
        var word = new Word("gehen", german.Id);
        var sense = word.AddLexeme(verb.Id).AddSense();
        var translation = sense.AddTranslation(english.Id, "go");
        var rejected = sense.AddTranslation(english.Id, "walk");
        db.Users.Add(user); db.UserLanguagePairs.Add(pair); db.Collections.Add(travel); db.Words.Add(word);
        await db.SaveChangesAsync();
        async Task<Guid> Save(Guid? target)
        {
            await using var concurrent = new LexiLoopDbContext(options);
            return (await new EfUserVocabularyService(concurrent, new CurrentUser(user.Id)).SaveMeaningAsync(
                new SaveUserMeaningRequest(pair.Id, translation.Id, target))).Id;
        }
        var identities = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Save(i % 2 == 0 ? null : travel.Id)));
        Assert.Single(identities.Distinct());
        Assert.Single(await db.UserMeanings.AsNoTracking().ToListAsync());
        var memberships = await db.CollectionItems.AsNoTracking().ToListAsync();
        Assert.Equal(2, memberships.Count);
        Assert.Contains(memberships, item => item.CollectionId == travel.Id);
        Assert.Contains(memberships, item => item.CollectionId == (db.Collections.Single(c => c.Kind == CollectionKind.Leitner)).Id);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_test_membership() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'intentional membership failure'; END $$;
            CREATE TRIGGER reject_test_membership BEFORE INSERT ON collection_items
            FOR EACH ROW EXECUTE FUNCTION reject_test_membership();
            """);
        await using (var failing = new LexiLoopDbContext(options))
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => new EfUserVocabularyService(failing, new CurrentUser(user.Id))
                .SaveMeaningAsync(new SaveUserMeaningRequest(pair.Id, rejected.Id, travel.Id)));
        }
        Assert.False(await db.UserMeanings.AsNoTracking().AnyAsync(m => m.SenseTranslationId == rejected.Id));
        Assert.Equal(2, await db.CollectionItems.CountAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_test_membership ON collection_items; DROP FUNCTION reject_test_membership();");
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private sealed class CurrentUser(Guid id) : ICurrentUserService { public Guid UserId => id; }
}
