using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class UserLanguagePairPreferenceTests
{
    [Fact]
    public async Task CreatingAndSelectingPairsPersistTheExistingUserFieldsAndExposeOnePreferredPair()
    {
        await using var db = Create();
        var user = new User("alice", "alice@example.test");
        var de = new Language("de", "German", "Deutsch", 1);
        var en = new Language("en", "English", "English", 2);
        db.AddRange(user, de, en); await db.SaveChangesAsync();
        var service = new EfUserLanguagePairService(db, new Current(user.Id));
        var first = await service.CreateLanguagePairAsync(new(de.Id, en.Id));
        var second = await service.CreateLanguagePairAsync(new(en.Id, de.Id));
        Assert.True(first.IsPreferred); Assert.True(second.IsPreferred);
        Assert.Equal(en.Id, user.PreferredSourceLanguageId);
        Assert.Equal(de.Id, user.PreferredTargetLanguageId);
        Assert.Equal(second.Id, Assert.Single(await service.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
        Assert.True((await service.SetPreferredLanguagePairAsync(first.Id))!.IsPreferred);
        db.ChangeTracker.Clear();
        var stored = await db.Users.SingleAsync();
        Assert.Equal(de.Id, stored.PreferredSourceLanguageId); Assert.Equal(en.Id, stored.PreferredTargetLanguageId);
        Assert.Equal(first.Id, Assert.Single(await service.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
        Assert.Equal(2, await db.UserLanguagePairs.CountAsync()); Assert.Equal(2, await db.Collections.CountAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    [Fact]
    public async Task ForeignAndMissingPairIdsCannotChangeEitherUsersPreference()
    {
        await using var db = Create();
        var alice = new User("alice", "alice@example.test"); var bob = new User("bob", "bob@example.test");
        var de = new Language("de", "German", "Deutsch", 1); var en = new Language("en", "English", "English", 2);
        db.AddRange(alice, bob, de, en); await db.SaveChangesAsync();
        var a = new EfUserLanguagePairService(db, new Current(alice.Id));
        var b = new EfUserLanguagePairService(db, new Current(bob.Id));
        var pairA = await a.CreateLanguagePairAsync(new(de.Id, en.Id));
        var pairB = await b.CreateLanguagePairAsync(new(en.Id, de.Id));
        Assert.Null(await a.SetPreferredLanguagePairAsync(pairB.Id));
        Assert.Null(await a.SetPreferredLanguagePairAsync(Guid.NewGuid()));
        Assert.Null(await a.SetPreferredLanguagePairAsync(Guid.Empty));
        Assert.Equal(pairA.Id, Assert.Single(await a.GetLanguagePairsAsync()).Id);
        Assert.Equal(pairB.Id, Assert.Single(await b.GetLanguagePairsAsync()).Id);
        Assert.Equal(de.Id, alice.PreferredSourceLanguageId); Assert.Equal(en.Id, bob.PreferredSourceLanguageId);
    }

    [Fact]
    public async Task InactiveLanguageIsRejectedWithoutReplacingThePreviousPreference()
    {
        await using var db = Create();
        var user = new User("alice", "alice@example.test");
        var de = new Language("de", "German", "Deutsch", 1); var en = new Language("en", "English", "English", 2);
        var fr = new Language("fr", "French", "Français", 3);
        db.AddRange(user, de, en, fr); await db.SaveChangesAsync();
        var service = new EfUserLanguagePairService(db, new Current(user.Id));
        var other = await service.CreateLanguagePairAsync(new(de.Id, fr.Id));
        var preferred = await service.CreateLanguagePairAsync(new(de.Id, en.Id));
        db.Entry(fr).Property(l => l.IsActive).CurrentValue = false; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ApplicationValidationException>(() => service.SetPreferredLanguagePairAsync(other.Id));
        Assert.Equal(preferred.Id, Assert.Single(await service.GetLanguagePairsAsync(), p => p.IsPreferred).Id);
    }

    private static LexiLoopDbContext Create() => new(new DbContextOptionsBuilder<LexiLoopDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private sealed class Current(Guid userId) : ICurrentUserService { public Guid UserId => userId; }
}
