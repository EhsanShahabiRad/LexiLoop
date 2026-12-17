using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Learning;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class LeitnerReviewServiceTests
{
    [Fact]
    public async Task DeckIsBoundedToDueLeitnerMembershipsAndPersistsProgressAcrossContexts()
    {
        await using var f = await Fixture.Create();
        var deck = await f.Service.GetDeckAsync(f.Pair.Id);
        Assert.Single(deck.Cards); Assert.Equal(1, deck.DueCount); Assert.Equal(2, deck.TotalCount);
        Assert.Equal("go", deck.Cards[0].TranslationText);
        var result = await f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 0, true));
        Assert.Equal(2, result.LeitnerBox); Assert.Equal(f.Clock.UtcNow.AddDays(3), result.NextReviewAtUtc);
        f.Db.ChangeTracker.Clear();
        deck = await f.Service.GetDeckAsync(f.Pair.Id);
        Assert.Empty(deck.Cards); Assert.Equal(0, deck.DueCount); Assert.Equal(1, deck.CorrectCount);
        Assert.Equal(2, deck.ReviewedCount);
        f.Clock.UtcNow = result.NextReviewAtUtc;
        Assert.Contains((await f.Service.GetDeckAsync(f.Pair.Id)).Cards, item => item.UserMeaningId == f.Due.Id);
    }

    [Fact]
    public async Task OwnershipMembershipAndExplicitAnswerAreRequired()
    {
        await using var f = await Fixture.Create();
        await Assert.ThrowsAsync<ApplicationValidationException>(() => f.Service.GetDeckAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => new EfLeitnerReviewService(f.Db, new UserContext(Guid.NewGuid()), f.Clock).GetDeckAsync(f.Pair.Id));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => f.Service.SubmitAsync(f.CustomOnly.Id, new(f.Pair.Id, 0, true)));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, null, false)));
        await Assert.ThrowsAsync<ApplicationValidationException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 0, null)));
        Assert.Equal(0, f.Due.ReviewCount);
    }

    [Fact]
    public async Task StaleDuplicateAndEarlyGradesDoNotCountAgain()
    {
        await using var f = await Fixture.Create();
        await Assert.ThrowsAsync<ConflictException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 1, true)));
        await f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 0, false));
        await Assert.ThrowsAsync<ConflictException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 0, false)));
        await Assert.ThrowsAsync<ConflictException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 1, true)));
        Assert.Equal(1, f.Due.ReviewCount); Assert.Equal(1, f.Due.IncorrectCount);
    }

    [Fact]
    public async Task RemovingAndReaddingMembershipPreservesScheduleAndCounters()
    {
        await using var f = await Fixture.Create();
        await f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 0, true));
        var member = await f.Db.CollectionItems.SingleAsync(item => item.UserMeaningId == f.Due.Id);
        f.Db.CollectionItems.Remove(member); await f.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<ApplicationValidationException>(() => f.Service.SubmitAsync(f.Due.Id, new(f.Pair.Id, 1, true)));
        f.Db.CollectionItems.Add(new CollectionItem(f.Leitner, f.Due)); await f.Db.SaveChangesAsync();
        Assert.Equal(0, (await f.Service.GetDeckAsync(f.Pair.Id)).DueCount);
        Assert.Equal(2, f.Due.LeitnerBox); Assert.Equal(1, f.Due.ReviewCount);
    }

    [Fact]
    public async Task QueueLimitsCardsButCountsAllMembers()
    {
        await using var f = await Fixture.Create();
        for (var i = 0; i < 25; i++) f.AddMeaning("extra-" + i, true);
        await f.Db.SaveChangesAsync(); var deck = await f.Service.GetDeckAsync(f.Pair.Id);
        Assert.Equal(20, deck.Cards.Count); Assert.Equal(26, deck.DueCount); Assert.Equal(27, deck.TotalCount);
        Assert.Equal(27, deck.Boxes.Sum(item => item.Count));
    }

    [Fact]
    public void ModelHasReviewConcurrencyAndBoxConstraint()
    {
        using var db = new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=design;Username=design").Options);
        var model = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(UserMeaning))!;
        Assert.True(model.FindProperty(nameof(UserMeaning.ReviewCount))!.IsConcurrencyToken);
        Assert.Equal(1, model.FindProperty(nameof(UserMeaning.LeitnerBox))!.GetDefaultValue());
        Assert.Contains(model.GetCheckConstraints(), item => item.Name == "ck_user_meanings_leitner_box");
    }

    private sealed record UserContext(Guid UserId) : ICurrentUserService;
    private sealed class Clock : IDateTimeProvider { public DateTime UtcNow { get; set; } = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc); }
    private sealed class Fixture : IAsyncDisposable
    {
        internal readonly LexiLoopDbContext Db = new(new DbContextOptionsBuilder<LexiLoopDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        internal readonly Clock Clock = new(); internal readonly Guid UserId = Guid.NewGuid();
        internal UserLanguagePair Pair = null!; internal Collection Leitner = null!;
        internal Collection Custom = null!; internal UserMeaning Due = null!; internal UserMeaning CustomOnly = null!;
        private PartOfSpeech pos = null!;
        internal EfLeitnerReviewService Service => new(Db, new UserContext(UserId), Clock);
        internal static async Task<Fixture> Create()
        {
            var f = new Fixture(); var de = new Language("de", "German", "Deutsch"); var en = new Language("en", "English", "English");
            f.Pair = new(f.UserId, de.Id, en.Id); f.Leitner = Collection.CreateLeitner(f.Pair); f.Custom = new(f.Pair, "Travel");
            f.pos = new("Verb", "verb"); f.Db.AddRange(de, en, f.Pair, f.Leitner, f.Custom, f.pos);
            f.Due = f.AddMeaning("go", true); f.CustomOnly = f.AddMeaning("custom", false);
            var later = f.AddMeaning("later", true); later.RecordReview(false, f.Clock.UtcNow.AddDays(-1), f.Clock.UtcNow.AddDays(10));
            await f.Db.SaveChangesAsync(); return f;
        }
        internal UserMeaning AddMeaning(string text, bool leitner)
        {
            var word = new Word(text, Pair.SourceLanguageId); var lexeme = word.AddLexeme(pos.Id);
            var sense = lexeme.AddSense(); var translation = sense.AddTranslation(Pair.TargetLanguageId, text);
            var meaning = new UserMeaning(Pair, translation, sense, lexeme, word);
            Db.Words.Add(word); Db.UserMeanings.Add(meaning);
            Db.CollectionItems.Add(new CollectionItem(leitner ? Leitner : Custom, meaning)); return meaning;
        }
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
}
