using System.Text.Json;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCorrectionReviewTests
{
    [Fact]
    public async Task DefaultAuthorizationDeniesBeforeStoreAccessAndStoreRejectsActorSpoofing()
    {
        var service = new DictionaryCorrectionReviewService(new DeniedDictionaryCorrectionReviewer(), new NoStore());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ListAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ShowAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExecuteAsync(Command()));
        using var offline = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(offline.Database.GetConnectionString()).Options;
        var reviewer = new TestReviewer();
        var store = new EfDictionaryAiRuntimeStore(options, new SystemDateTimeProvider(), correctionReviewer: reviewer);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.ListAsync(
            reviewer.Actor with { Subject = "spoof" }, 0, 10, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.ShowAsync(
            reviewer.Actor with { Kind = DictionaryCorrectionReviewerKind.System }, Guid.NewGuid(), default));
        reviewer.Denied = true;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.ListAsync(reviewer.Actor, 0, 10, default));
    }

    [Fact]
    public void TypedPatchRejectsUnknownMissingDuplicateUnicodeAndOversizeValues()
    {
        var valid = Patch("translation", new ReviewTranslation("do", "en", null, null));
        Assert.Single(DictionaryCorrectionReviewPatch.Parse(valid));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(valid.Replace("\"after\":", "\"extra\":1,\"after\":")));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(valid.Replace("\"usageNote\":null,", "")));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(valid.Replace("\"kind\":\"translation\"", "\"kind\":\"translation\",\"kind\":\"translation\"")));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(valid.Replace("\"translationText\":\"do\"", "\"translationText\":\"\\uD800\"")));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(Patch("relation", new ReviewRelation(new string('x', 4097)))));
        Assert.ThrowsAny<Exception>(() => DictionaryCorrectionReviewPatch.Parse(valid.Replace("\"kind\":\"translation\"", "\"kind\":\"word\"")));
        using var document = JsonDocument.Parse(valid);
        var item = document.RootElement.GetProperty("items")[0].Clone();
        var duplicate = JsonSerializer.Serialize(new { schemaVersion = DictionaryCorrectionReviewPatch.Version, items = new[] { item, item } });
        Assert.Throws<ArgumentException>(() => DictionaryCorrectionReviewPatch.Parse(duplicate));
        Assert.Throws<ArgumentException>(() => DictionaryCorrectionReviewPatch.Parse(new string(' ', 65537)));
        Assert.Throws<ArgumentException>(() => DictionaryCorrectionReviewPatch.RequiredText(new string('\u0344', 4096)));
    }

    [Fact]
    public void StateMachineSeparatesApprovalApplicationEditingAndTerminalDenial()
    {
        var now = DateTime.UtcNow;
        var p = new DictionaryCorrectionProposal(Guid.NewGuid(), Guid.NewGuid(), DictionaryCorrectionOperationKind.CoreCoverage, "{}", now);
        var draft = Guid.NewGuid();
        var actor = DictionaryCorrectionReviewerKind.AuthenticatedUser;
        p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Edited, 1, draft, actor, "operator", null, null, now);
        p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Approved, 2, draft, actor, "operator", null, null, now);
        Assert.Equal(DictionaryCorrectionStatus.Approved, p.Status);
        Assert.Equal(3, p.ReviewVersion);
        Assert.Null(p.ReviewEvents.Last().AppliedAudit);
        Assert.Throws<InvalidOperationException>(() => p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Applied,
            3, Guid.NewGuid(), actor, "operator", null, "{}", now));
        var replacement = Guid.NewGuid();
        p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Edited, 3, replacement, actor, "operator", null, null, now);
        Assert.Equal(DictionaryCorrectionStatus.Pending, p.Status);
        p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Denied, 4, null, actor, "operator", "Incorrect suggestion", null, now);
        Assert.Equal(replacement, p.SelectedReviewRevisionId);
        p.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, now);
        Assert.Equal(DictionaryCorrectionStatus.Denied, p.Status);
        Assert.Equal(5, p.ReviewVersion);
        Assert.Throws<InvalidOperationException>(() => p.Decide(Guid.NewGuid(), DictionaryCorrectionReviewAction.Approved, 5,
            replacement, actor, "operator", null, null, now));
        Assert.Throws<ArgumentException>(() => new DictionaryCorrectionReviewEvent(p.Id, draft, Guid.NewGuid(),
            DictionaryCorrectionReviewAction.Approved, 1, DictionaryCorrectionReviewerKind.System,
            "lexiloop-correction-store", null, null, now));
    }

    [Fact]
    public void CurrentReviewModelHasExactContractAndSameProposalForeignKeys()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model = db.GetService<IDesignTimeModel>().Model;
        var draft = model.FindEntityType(typeof(DictionaryCorrectionReviewRevision))!;
        var e = model.FindEntityType(typeof(DictionaryCorrectionReviewEvent))!;
        Assert.Equal(10, draft.GetProperties().Count());
        Assert.Equal(12, e.GetProperties().Count());
        Assert.Equal(7, draft.GetCheckConstraints().Count());
        Assert.Equal(7, e.GetCheckConstraints().Count());
        Assert.Contains(draft.GetForeignKeys(), f => f.Properties.Count == 2 && f.PrincipalEntityType.ClrType == typeof(DictionaryCorrectionProposalRevision));
        Assert.Contains(e.GetForeignKeys(), f => f.Properties.Count == 2 && f.PrincipalEntityType.ClrType == typeof(DictionaryCorrectionReviewRevision));
        Assert.All(draft.GetForeignKeys().Concat(e.GetForeignKeys()), f => Assert.Equal(DeleteBehavior.Restrict, f.DeleteBehavior));
        Assert.All(draft.GetProperties().Concat(e.GetProperties()), p => Assert.False(p.IsShadowProperty()));
        Assert.Empty(draft.GetSeedData());
        Assert.Empty(e.GetSeedData());
    }

    [Fact]
    public void FreshnessInvalidationCannotManufactureVerificationOrReleaseUnrelatedBlocks()
    {
        var owner = new Word("gehen", Guid.NewGuid()).AddLexeme(Guid.NewGuid());
        foreach (var status in Enum.GetValues<DictionaryComponentReviewStatus>())
        {
            var state = new DictionaryComponentState(owner, DictionaryComponentType.GrammarMorphology,
                DictionaryComponentCoverageStatus.Complete, status, "de-verb-v1", contentRevision: 5, reviewedRevision: 5,
                lastReviewSourceId: Guid.NewGuid(), lastReviewedAtUtc: DateTime.UtcNow);
            state.InvalidateAfterReviewedChange(false, DateTime.UtcNow);
            Assert.Equal(6, state.ContentRevision);
            Assert.Null(state.ReviewedRevision);
            Assert.Null(state.LastReviewSourceId);
            Assert.Null(state.LastReviewedAtUtc);
            Assert.Null(state.NextReviewAtUtc);
            Assert.Equal(DictionaryComponentCoverageStatus.Partial, state.CoverageStatus);
            Assert.Equal(status is DictionaryComponentReviewStatus.NeedsReview or DictionaryComponentReviewStatus.Rejected
                ? status : DictionaryComponentReviewStatus.Unreviewed, state.ReviewStatus);
            state.InvalidateAfterReviewedChange(true, DateTime.UtcNow);
            Assert.Equal(status == DictionaryComponentReviewStatus.Rejected
                ? DictionaryComponentReviewStatus.Rejected : DictionaryComponentReviewStatus.Unreviewed, state.ReviewStatus);
        }
    }

    internal static string Patch(string kind, object after, Guid? id = null) =>
        JsonSerializer.Serialize(new { schemaVersion = DictionaryCorrectionReviewPatch.Version,
            items = new[] { new { kind, targetId = id ?? Guid.NewGuid(), after } } }, DictionaryCorrectionReviewPatch.Json);
    private static DictionaryReviewCommand Command() => new(Guid.NewGuid(), Guid.NewGuid(), 1, DictionaryCorrectionReviewAction.Denied, Reason: "reason");

    internal sealed class TestReviewer : IDictionaryCorrectionReviewer
    {
        internal DictionaryReviewer Actor = new(DictionaryCorrectionReviewerKind.AuthenticatedUser, "fixture-operator");
        internal bool Denied;
        public DictionaryReviewer RequireAuthorized() => Denied ? throw new UnauthorizedAccessException() : Actor;
    }

    private sealed class NoStore : IDictionaryCorrectionReviewStore
    {
        public Task<IReadOnlyList<DictionaryReviewSummary>> ListAsync(DictionaryReviewer a, int o, int n, CancellationToken t) => throw new Exception("Store must not run.");
        public Task<DictionaryReviewDetail?> ShowAsync(DictionaryReviewer a, Guid id, CancellationToken t) => throw new Exception("Store must not run.");
        public Task<DictionaryReviewReceipt> ExecuteAsync(DictionaryReviewer a, DictionaryReviewCommand c, CancellationToken t) => throw new Exception("Store must not run.");
    }
}
