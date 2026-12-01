using System.Reflection;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryLegacyIdentityTests
{
    private static readonly DictionaryAiLexicalIdentity Simple =
        new(DictionaryAiLexicalIdentity.Profile, "simple");

    [Fact]
    public async Task ScopedIdentitySurvivesFreshWorkerScopesWithoutAnnotatingTheImportedOwner()
    {
        var options = Options();
        Guid rootId, ownerId;
        await using (var setup = new LexiLoopDbContext(options))
        {
            var fixture = await SeedAsync(setup);
            rootId = fixture.Root.Id;
            ownerId = fixture.Owner.Id;
        }
        await using var db = new LexiLoopDbContext(options);
        var owner = await db.WordLexemes.Include(item => item.Word).Include(item => item.GrammarProfiles).SingleAsync();
        var store = Store(options);
        var effective = await EffectiveAsync(store, db, rootId, owner);
        Assert.Equal(Simple, effective);
        Assert.Null(owner.FeaturesJson);
        Assert.Equal("legacy_verb_key", owner.LexemeKey);
        Assert.Equal(ownerId, owner.Id);
        Assert.Single(await db.WordLexemes.ToArrayAsync());
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
    }

    [Theory]
    [InlineData("wrong_lemma")]
    [InlineData("wrong_owner")]
    [InlineData("wrong_operation")]
    [InlineData("blocked")]
    [InlineData("failed")]
    public async Task ScopedProofCannotBeReboundOrReusedAfterFailure(string failure)
    {
        var options = Options();
        await using var db = new LexiLoopDbContext(options);
        var fixture = await SeedAsync(db);
        var candidate = fixture.Candidate;
        if (failure is "wrong_lemma" or "wrong_owner" or "wrong_operation")
        {
            candidate = new(failure == "wrong_operation" ? Guid.NewGuid() : fixture.Root.Id,
                fixture.Page.Id, 2, "different_candidate", failure == "wrong_lemma" ? "gehen" : "sehen",
                "verb", LexicalEntryKind.Word, Simple.ProfileVersion, Simple.VariantCode, fixture.Now);
            candidate.Bind(failure == "wrong_owner" ? Guid.NewGuid() : fixture.Owner.Id, fixture.Now);
        }
        if (failure is "blocked" or "failed")
            candidate.Fail("pending_review", failure == "blocked", fixture.Now);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            EffectiveAsync(Store(options), db, fixture.Root.Id, fixture.Owner, candidate));
    }

    [Fact]
    public async Task NewSiblingInvalidatesAnEarlierUnambiguousLegacyBinding()
    {
        var options = Options();
        await using var db = new LexiLoopDbContext(options);
        var fixture = await SeedAsync(db);
        Assert.Equal(Simple, await EffectiveAsync(Store(options), db, fixture.Root.Id, fixture.Owner));
        fixture.Owner.Word.AddLexeme(fixture.Owner.PartOfSpeechId, lexemeKey: "second_legacy_key");
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            EffectiveAsync(Store(options), db, fixture.Root.Id, fixture.Owner));
    }

    [Theory]
    [InlineData("column")]
    [InlineData("legacy_json")]
    [InlineData("current_json")]
    public async Task PositiveGrammarEvidenceCannotBeOverriddenByTheModel(string evidence)
    {
        var options = Options();
        await using var db = new LexiLoopDbContext(options);
        var fixture = await SeedAsync(db);
        fixture.Owner.AddGrammarProfile("verb_grammar", isSeparable: evidence == "column" ? true : null,
            featuresJson: evidence switch
            {
                "legacy_json" => """{"verb_type":{"separability":"separable"}}""",
                "current_json" => """{"profile":{"classification":[{"key":"separability","assessmentStatus":"known","values":["separable"],"note":null}]}}""",
                _ => null
            });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            EffectiveAsync(Store(options), db, fixture.Root.Id, fixture.Owner));
        Assert.Null(fixture.Owner.FeaturesJson);
    }

    [Fact]
    public async Task MissingIdentityAloneDoesNotEstablishPermissionWithoutAcceptedDiscoveryProof()
    {
        var options = Options();
        await using var db = new LexiLoopDbContext(options);
        var fixture = await SeedAsync(db, false);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            EffectiveAsync(Store(options), db, fixture.Root.Id, fixture.Owner));
        Assert.Null(fixture.Owner.FeaturesJson);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompatibleFreshDiscoveryProofCanBeReusedButStaleContextCannot(bool changedContext)
    {
        var options = Options();
        await using var db = new LexiLoopDbContext(options);
        var fixture = await SeedAsync(db);
        fixture.Candidate.MarkUsable(fixture.Now);
        fixture.Root.BeginDiscovery(fixture.Now);
        fixture.Root.AcceptPage(1, true, 1, fixture.Now);
        fixture.Root.PublishMember(fixture.Now);
        fixture.Root.MarkCoreReady(fixture.Now);
        fixture.Root.Close(fixture.Now);
        var next = new DictionaryQueryOperation("sehen", fixture.Root.QueryLanguageId,
            fixture.Root.LearningLanguageId, fixture.Root.ReferenceLanguageId, fixture.Root.AllocationId,
            changedContext ? """{"changed":true}""" : "{}", fixture.Now, fixture.Now);
        next.SkipDiscovery(fixture.Now);
        db.Add(next);
        await db.SaveChangesAsync();
        if (changedContext)
            await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
                EffectiveAsync(Store(options), db, next.Id, fixture.Owner));
        else
        {
            Assert.Equal(Simple, await EffectiveAsync(Store(options), db, next.Id, fixture.Owner));
            Assert.Empty(await db.DictionaryQueryCandidates.Where(item => item.OperationId == next.Id).ToArrayAsync());
            Assert.Null(fixture.Owner.FeaturesJson);
            Assert.False(db.ChangeTracker.HasChanges());
        }
    }

    private static DbContextOptions<LexiLoopDbContext> Options() =>
        new DbContextOptionsBuilder<LexiLoopDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static EfDictionaryAiRuntimeStore Store(DbContextOptions<LexiLoopDbContext> options) =>
        new(options, new DictionaryRuntimeTestDatabase.TestClock());

    private static async Task<DictionaryAiLexicalIdentity> EffectiveAsync(EfDictionaryAiRuntimeStore store,
        LexiLoopDbContext db, Guid operationId, WordLexeme owner, DictionaryQueryCandidate? candidate = null)
    {
        var method = typeof(EfDictionaryAiRuntimeStore).GetMethod("QueryEffectiveIdentityAsync",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        var task = (Task<DictionaryAiLexicalIdentity>)method.Invoke(store,
            [db, operationId, owner, candidate, CancellationToken.None])!;
        return await task;
    }

    private static async Task<Fixture> SeedAsync(LexiLoopDbContext db, bool bind = true)
    {
        await db.Database.EnsureCreatedAsync();
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var verb = await db.PartsOfSpeech.Where(item => item.Code == "verb").Select(item => item.Id).SingleAsync();
        var word = new Word("sehen", german);
        var owner = word.AddLexeme(verb, lexemeKey: "legacy_verb_key");
        owner.AddSense().AddTranslation(english, "to see");
        var now = DateTime.UtcNow;
        var root = new DictionaryQueryOperation("sehen", german, german, english, Guid.NewGuid(), "{}", now, now);
        var page = new DictionaryQueryPage(root.Id, 1, now);
        var candidate = new DictionaryQueryCandidate(root.Id, page.Id, 1, "candidate_1",
            "sehen", "verb", LexicalEntryKind.Word, Simple.ProfileVersion, Simple.VariantCode, now);
        db.AddRange(word, root, page);
        if (bind)
        {
            candidate.Bind(owner.Id, now);
            db.Add(candidate);
        }
        await db.SaveChangesAsync();
        return new(root, page, candidate, owner, now);
    }

    private sealed record Fixture(DictionaryQueryOperation Root, DictionaryQueryPage Page,
        DictionaryQueryCandidate Candidate, WordLexeme Owner, DateTime Now);
}

