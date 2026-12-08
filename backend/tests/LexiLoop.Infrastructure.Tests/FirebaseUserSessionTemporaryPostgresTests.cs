using LexiLoop.Application.Authentication;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class AuthTemporaryPostgresFactAttribute : FactAttribute
{
    public AuthTemporaryPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_AUTH_TEMP_POSTGRES") != "1")
            Skip = "Requires approved original-local PostgreSQL; all writes use connection-local TEMP tables.";
    }
}

public sealed class FirebaseUserSessionTemporaryPostgresTests
{
    private static AuthenticatedIdentity Identity(string uid, string? email = null) =>
        new(uid, email ?? uid + "@example.test", uid, null, true, DateTime.UtcNow.AddMinutes(-5));

    [AuthTemporaryPostgresFact]
    public async Task UID_reuse_preserves_role_preferences_and_data_and_email_collision_never_merges()
    {
        await using var f = await Fixture.Create();
        await using var db = f.Open();
        var service = new EfUserSessionService(db);
        var identity = Identity("alice");
        var first = await service.SynchronizeAsync(identity);
        Assert.Equal("user", first.Role);
        Assert.Equal(first.Id, (await service.SynchronizeAsync(identity)).Id);
        Assert.Single(await db.Users.ToArrayAsync());
        Assert.Empty(await db.UserLanguagePairs.ToArrayAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
        var user = await db.Users.SingleAsync();
        var languages = await db.Languages.OrderBy(l => l.Code).ToArrayAsync();
        user.SetPreferredLanguagePair(languages[0].Id, languages[1].Id);
        db.Entry(user).Property(u => u.Role).CurrentValue = UserRole.Admin; // TEMP-only backend role assignment.
        await db.SaveChangesAsync();
        var updated = await service.SynchronizeAsync(identity with
        { Email = "new@example.test", DisplayName = "Updated", AuthenticatedAtUtc = DateTime.UtcNow.AddMinutes(-1) });
        Assert.Equal(first.Id, updated.Id);
        Assert.Equal("admin", updated.Role);
        Assert.Equal("Updated", updated.DisplayName);
        Assert.Equal(languages[0].Id, user.PreferredSourceLanguageId);
        var login = user.LastLoginAtUtc;
        await service.SynchronizeAsync(identity with { Email = "new@example.test" });
        Assert.Equal(login, user.LastLoginAtUtc);
        await Assert.ThrowsAsync<ConflictException>(() => service.SynchronizeAsync(Identity("bob", "new@example.test")));
        Assert.Single(await db.Users.ToArrayAsync());
        Assert.Null(await service.FindAsync("bob"));
        Assert.Equal(first.Id, (await service.FindAsync("alice"))!.Id);
        Assert.Equal("alice", (await db.Users.SingleAsync()).FirebaseUid);
    }

    [AuthTemporaryPostgresFact]
    public async Task Pair_vocabulary_collection_and_lookup_operations_enforce_the_real_local_user()
    {
        await using var f = await Fixture.Create();
        await using var db = f.Open();
        var sessions = new EfUserSessionService(db);
        var alice = await sessions.SynchronizeAsync(Identity("alice"));
        var bob = await sessions.SynchronizeAsync(Identity("bob"));
        var a = Current("alice", alice.Id); var b = Current("bob", bob.Id);
        var de = await db.Languages.SingleAsync(l => l.Code == "de");
        var en = await db.Languages.SingleAsync(l => l.Code == "en");
        var pos = await db.PartsOfSpeech.SingleAsync(p => p.Code == "verb");
        var pairsA = new EfUserLanguagePairService(db, a); var pairsB = new EfUserLanguagePairService(db, b);
        var pairA = await pairsA.CreateLanguagePairAsync(new(de.Id, en.Id));
        var pairB = await pairsB.CreateLanguagePairAsync(new(de.Id, en.Id));
        Assert.Equal(pairA.Id, Assert.Single(await pairsA.GetLanguagePairsAsync()).Id);
        Assert.Equal(pairB.Id, Assert.Single(await pairsB.GetLanguagePairsAsync()).Id);
        var word = new Word("gehen", de.Id);
        var sense = word.AddLexeme(pos.Id).AddSense(de.Id, "sich bewegen");
        var translation = sense.AddTranslation(en.Id, "go");
        db.Words.Add(word); await db.SaveChangesAsync();
        var vocabularyA = new EfUserVocabularyService(db, a); var vocabularyB = new EfUserVocabularyService(db, b);
        var meaning = await vocabularyA.SaveMeaningAsync(new(pairA.Id, translation.Id));
        Assert.Single(await vocabularyA.GetSavedMeaningsAsync(pairA.Id));
        Assert.Empty(await vocabularyB.GetSavedMeaningsAsync(pairB.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => vocabularyB.GetSavedMeaningsAsync(pairA.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => vocabularyB.SaveMeaningAsync(new(pairA.Id, translation.Id)));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => vocabularyB.RemoveMeaningAsync(meaning.Id));
        var collectionsA = new EfCollectionService(db, a); var collectionsB = new EfCollectionService(db, b);
        var custom = await collectionsA.CreateCollectionAsync(new(pairA.Id, "Alice only", null, []));
        var item = await collectionsA.AddItemAsync(custom.Id, meaning.Id);
        Assert.Single(await collectionsA.GetItemsAsync(custom.Id));
        Assert.Single(await collectionsB.GetCollectionsAsync(pairB.Id)); // Bob's own default Leitner only.
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.GetCollectionsAsync(pairA.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.GetItemsAsync(custom.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.RenameCollectionAsync(custom.Id, new("Hijacked")));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.DeleteCollectionAsync(custom.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.AddItemAsync(custom.Id, meaning.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => collectionsB.RemoveItemAsync(custom.Id, meaning.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => new EfDictionaryLookupService(db, b)
            .LookupAsync(new("de", "en", "gehen", pairA.Id)));
        Assert.Single(await db.UserMeanings.ToArrayAsync());
        Assert.Single(await db.CollectionItems.ToArrayAsync());
        Assert.Equal(2, await db.Users.CountAsync());
    }

    [AuthTemporaryPostgresFact]
    public async Task No_development_identity_is_created_for_an_unknown_local_user()
    {
        await using var f = await Fixture.Create();
        await using var db = f.Open();
        var de = await db.Languages.SingleAsync(l => l.Code == "de");
        var en = await db.Languages.SingleAsync(l => l.Code == "en");
        var service = new EfUserLanguagePairService(db, Current("unregistered", Guid.NewGuid()));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => service.CreateLanguagePairAsync(new(de.Id, en.Id)));
        Assert.Empty(await db.Users.ToArrayAsync());
        Assert.Empty(await db.UserLanguagePairs.ToArrayAsync());
        Assert.Empty(await db.Collections.ToArrayAsync());
    }


    [AuthTemporaryPostgresFact]
    public async Task Preferred_pair_survives_new_context_and_login_without_browser_state()
    {
        await using var f = await Fixture.Create();
        Guid userId, firstId;
        await using (var db = f.Open())
        {
            var local = await new EfUserSessionService(db).SynchronizeAsync(Identity("pair-owner"));
            userId = local.Id;
            var de = await db.Languages.SingleAsync(l => l.Code == "de");
            var en = await db.Languages.SingleAsync(l => l.Code == "en");
            var service = new EfUserLanguagePairService(db, Current("pair-owner", userId));
            var first = await service.CreateLanguagePairAsync(new(de.Id, en.Id)); firstId = first.Id;
            var second = await service.CreateLanguagePairAsync(new(en.Id, de.Id));
            Assert.Equal(second.Id, Assert.Single(await service.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
            Assert.True((await service.SetPreferredLanguagePairAsync(firstId))!.IsPreferred);
        }
        await using (var db = f.Open())
        {
            await new EfUserSessionService(db).SynchronizeAsync(Identity("pair-owner") with { DisplayName = "Same account, new login" });
            var service = new EfUserLanguagePairService(db, Current("pair-owner", userId));
            var list = await service.GetLanguagePairsAsync();
            var preferred = Assert.Single(list, p => p.IsPreferred);
            Assert.Equal(firstId, preferred.Id);
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            Assert.Equal(preferred.SourceLanguage.Id, user.PreferredSourceLanguageId);
            Assert.Equal(preferred.TargetLanguage.Id, user.PreferredTargetLanguageId);
            await service.SetPreferredLanguagePairAsync(firstId);
            Assert.Equal(2, await db.UserLanguagePairs.CountAsync()); Assert.Equal(2, await db.Collections.CountAsync());
            Assert.Empty(await db.UserMeanings.ToArrayAsync()); Assert.Empty(await db.CollectionItems.ToArrayAsync());
        }
    }

    [AuthTemporaryPostgresFact]
    public async Task Preferred_pair_write_cannot_target_another_users_pair()
    {
        await using var f = await Fixture.Create(); await using var db = f.Open();
        var sessions = new EfUserSessionService(db);
        var alice = await sessions.SynchronizeAsync(Identity("pair-alice"));
        var bob = await sessions.SynchronizeAsync(Identity("pair-bob"));
        var de = await db.Languages.SingleAsync(l => l.Code == "de"); var en = await db.Languages.SingleAsync(l => l.Code == "en");
        var a = new EfUserLanguagePairService(db, Current("pair-alice", alice.Id));
        var b = new EfUserLanguagePairService(db, Current("pair-bob", bob.Id));
        var first = await a.CreateLanguagePairAsync(new(de.Id, en.Id));
        var second = await b.CreateLanguagePairAsync(new(en.Id, de.Id));
        Assert.Null(await b.SetPreferredLanguagePairAsync(first.Id));
        Assert.Null(await b.SetPreferredLanguagePairAsync(Guid.NewGuid()));
        db.ChangeTracker.Clear();
        Assert.Equal(first.Id, Assert.Single(await a.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
        Assert.Equal(second.Id, Assert.Single(await b.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
    }


    [AuthTemporaryPostgresFact]
    public async Task Preferred_pair_writes_both_columns_even_when_the_tracked_user_is_stale()
    {
        await using var f = await Fixture.Create();
        Guid userId, firstId, secondId;
        await using (var setup = f.Open())
        {
            userId = (await new EfUserSessionService(setup).SynchronizeAsync(Identity("pair-stale"))).Id;
            var de = await setup.Languages.SingleAsync(l => l.Code == "de");
            var en = await setup.Languages.SingleAsync(l => l.Code == "en");
            var service = new EfUserLanguagePairService(setup, Current("pair-stale", userId));
            firstId = (await service.CreateLanguagePairAsync(new(de.Id, en.Id))).Id;
            secondId = (await service.CreateLanguagePairAsync(new(en.Id, de.Id))).Id;
            await service.SetPreferredLanguagePairAsync(firstId);
        }
        await using var stale = f.Open();
        await stale.Users.SingleAsync(u => u.Id == userId);
        await using (var newer = f.Open())
            await new EfUserLanguagePairService(newer, Current("pair-stale", userId)).SetPreferredLanguagePairAsync(secondId);
        await new EfUserLanguagePairService(stale, Current("pair-stale", userId)).SetPreferredLanguagePairAsync(firstId);
        await using var check = f.Open();
        Assert.Equal(firstId, Assert.Single(await new EfUserLanguagePairService(check, Current("pair-stale", userId))
            .GetLanguagePairsAsync(), p => p.IsPreferred).Id);
    }

    private static CurrentUserContext Current(string subject, Guid id)
    {
        var current = new CurrentUserContext();
        current.Authenticate(Identity(subject)); current.Resolve(id); return current;
    }

    private sealed class Fixture(NpgsqlConnection connection, DbContextOptions<LexiLoopDbContext> options, string original) : IAsyncDisposable
    {
        internal LexiLoopDbContext Open() => new(options);
        internal static async Task<Fixture> Create()
        {
            var environmentFile = Environment.GetEnvironmentVariable("LEXILOOP_AUTH_ENV_FILE");
            if (!string.IsNullOrWhiteSpace(environmentFile)) DotNetEnv.Env.Load(environmentFile);
            using var configured = new LexiLoopDbContextFactory().CreateDbContext([]);
            var settings = new NpgsqlConnectionStringBuilder(configured.Database.GetConnectionString());
            Assert.Contains(settings.Host, new[] { "localhost", "127.0.0.1", "::1" });
            Assert.Equal(5432, settings.Port); Assert.Equal("lexiloop_dv", settings.Database);
            settings.Pooling = false; settings.IncludeErrorDetail = false;
            var connection = new NpgsqlConnection(settings.ConnectionString);
            await connection.OpenAsync();
            try
            {
                var original = await PublicCounts(connection);
                var script = configured.Database.GenerateCreateScript().Replace("CREATE TABLE ", "CREATE TEMP TABLE ", StringComparison.Ordinal);
                await using (var sql = new NpgsqlCommand(script, connection) { CommandTimeout = 30 }) await sql.ExecuteNonQueryAsync();
                await using (var sql = new NpgsqlCommand("SET search_path = pg_temp, public", connection)) await sql.ExecuteNonQueryAsync();
                return new(connection, new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(connection).Options, original);
            }
            catch { await connection.DisposeAsync(); throw; }
        }

        private static async Task<string> PublicCounts(NpgsqlConnection connection)
        {
            await using var command = new NpgsqlCommand("""
                SELECT json_build_array(
                  (SELECT count(*) FROM public.users),(SELECT count(*) FROM public.user_language_pairs),
                  (SELECT count(*) FROM public.user_meanings),(SELECT count(*) FROM public.collections),
                  (SELECT count(*) FROM public.collection_items),(SELECT count(*) FROM public.collection_tags),
                  (SELECT count(*) FROM public.words),(SELECT count(*) FROM public.word_senses),
                  (SELECT count(*) FROM public.sense_translations),(SELECT count(*) FROM public.dictionary_component_states),
                  (SELECT count(*) FROM public.dictionary_correction_proposals),
                  (SELECT count(*) FROM public."__EFMigrationsHistory"))::text
                """, connection);
            return (string)(await command.ExecuteScalarAsync())!;
        }
        public async ValueTask DisposeAsync()
        {
            try { Assert.Equal(original, await PublicCounts(connection)); }
            finally { await connection.DisposeAsync(); }
        }
    }
}
