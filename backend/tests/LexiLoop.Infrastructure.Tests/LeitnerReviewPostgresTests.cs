using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class LeitnerReviewPostgresTests
{
    [CollectionSavePostgresFact]
    public async Task MigrationPreservesExistingLearningAndConcurrentGradesCommitOnce()
    {
        var directory = Environment.GetEnvironmentVariable("LEXILOOP_COLLECTION_SAVE_PGDATA");
        Assert.False(string.IsNullOrWhiteSpace(directory));
        var settings = new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = 55480,
            Username = "lexiloop_test", Database = "postgres", Pooling = false };
        await using var admin = new NpgsqlConnection(settings.ConnectionString); await admin.OpenAsync();
        await using (var guard = new NpgsqlCommand("SELECT current_user, current_setting('port'), current_setting('data_directory')", admin))
        await using (var reader = await guard.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync()); Assert.Equal("lexiloop_test", reader.GetString(0)); Assert.Equal("55480", reader.GetString(1));
            Assert.Equal(Path.GetFullPath(directory!).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(reader.GetString(2)).TrimEnd(Path.DirectorySeparatorChar), ignoreCase: true);
        }
        var name = "lexiloop_leitner_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin)) await create.ExecuteNonQueryAsync();
        settings.Database = name;
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(settings.ConnectionString).Options;
        await using var db = new LexiLoopDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261207222634_AddTranslationReferenceDefinitions");
        var de = await db.Languages.SingleAsync(item => item.Code == "de"); var en = await db.Languages.SingleAsync(item => item.Code == "en");
        var pos = await db.PartsOfSpeech.SingleAsync(item => item.Code == "verb");
        var user = new User("leitner-test", "leitner@example.test"); var pair = new UserLanguagePair(user.Id, de.Id, en.Id);
        var collection = Collection.CreateLeitner(pair); var word = new Word("gehen", de.Id); var lexeme = word.AddLexeme(pos.Id);
        var sense = lexeme.AddSense(); var translation = sense.AddTranslation(en.Id, "go");
        db.AddRange(user, pair, collection, word); await db.SaveChangesAsync();
        var meaning = new UserMeaning(pair, translation, sense, lexeme, word);
        var previous = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_meanings(id, language_pair_id, sense_translation_id, learning_status,
                review_count, correct_count, incorrect_count, last_reviewed_at_utc, next_review_at_utc, added_at_utc, updated_at_utc)
            VALUES ({meaning.Id}, {pair.Id}, {translation.Id}, 'learning', 7, 5, 2, {previous}, {previous.AddDays(1)}, {previous}, {previous})
            """);
        await db.Database.MigrateAsync(); db.ChangeTracker.Clear();
        var migrated = await db.UserMeanings.SingleAsync();
        Assert.Equal(1, migrated.LeitnerBox); Assert.Equal(7, migrated.ReviewCount); Assert.Equal(5, migrated.CorrectCount);
        Assert.Equal(2, migrated.IncorrectCount); Assert.Equal(previous, migrated.LastReviewedAtUtc);
        Assert.Equal(previous.AddDays(1), migrated.NextReviewAtUtc);
        db.CollectionItems.Add(new CollectionItem(collection, migrated)); await db.SaveChangesAsync();
        var clock = new Clock(); var service = new EfLeitnerReviewService(db, new CurrentUser(user.Id), clock);
        var queue = await service.GetDeckAsync(pair.Id); Assert.Single(queue.Cards); Assert.Equal(1, queue.DueCount);
        var barrier = new ConcurrentSaves();
        var competingOptions = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(settings.ConnectionString).AddInterceptors(barrier).Options;
        async Task<bool> Grade(bool correct)
        {
            await using var concurrent = new LexiLoopDbContext(competingOptions);
            try { await new EfLeitnerReviewService(concurrent, new CurrentUser(user.Id), clock).SubmitAsync(migrated.Id, new(pair.Id, 7, correct)); return true; }
            catch (ConflictException) { return false; }
        }
        var outcomes = await Task.WhenAll(Grade(true), Grade(false)); Assert.Single(outcomes, item => item);
        db.ChangeTracker.Clear(); var final = await db.UserMeanings.SingleAsync();
        Assert.Equal(8, final.ReviewCount); Assert.Equal(8, final.CorrectCount + final.IncorrectCount);
        Assert.Empty((await service.GetDeckAsync(pair.Id)).Cards);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE user_meanings SET leitner_box = 6"));
        Assert.Equal(1, await db.UserMeanings.CountAsync()); Assert.Equal(1, await db.CollectionItems.CountAsync());
    }

    private sealed class ConcurrentSaves : SaveChangesInterceptor
    {
        private int arrived;
        private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref arrived) == 2) release.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }
    private sealed record CurrentUser(Guid UserId) : ICurrentUserService;
    private sealed class Clock : IDateTimeProvider { public DateTime UtcNow => new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc); }
}
