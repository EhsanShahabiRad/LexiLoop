using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Domain.Tests;

public sealed class DictionaryQueryTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void RootUsesValidatedEntryClockAndNeverResetsExpiry()
    {
        var root = Root();
        Assert.Equal(Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), root.ExpiresAtUtc);
        Assert.Equal(Now, root.RequestedAtUtc);
        Assert.Equal(Now.AddSeconds(1), root.CreatedAtUtc);
        root.Start(Now.AddSeconds(2));
        root.PublishMember(Now.AddSeconds(3));
        root.AcceptPage(1, true, 1, Now.AddSeconds(4));
        root.MarkCoreReady(Now.AddSeconds(5));
        var review = root.NextDiscoveryReviewAtUtc;
        root.MarkCoreReady(Now.AddSeconds(6));
        Assert.Equal(review, root.NextDiscoveryReviewAtUtc);
        root.Close(Now.AddSeconds(7));
        root.RequestOptional(Now.AddSeconds(8));
        Assert.Equal(Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), root.ExpiresAtUtc);
        Assert.Equal(Now.AddSeconds(2408), root.OptionalDeadlineAtUtc);
        Assert.Null(root.ClosedAtUtc);
        Assert.Throws<InvalidOperationException>(() => root.RequestOptional(Now.AddSeconds(9)));
    }

    [Fact]
    public void ContinuingSixteenthPageIsLimitedNotExhaustedOrFresh()
    {
        var root = Root();
        for (var page = 1; page <= 16; page++)
            root.AcceptPage(page, false, page * 4, Now.AddSeconds(page + 1));
        Assert.Equal(DictionaryQueryDiscoveryState.Limited, root.DiscoveryState);
        Assert.Equal("candidate_limit", root.LastFailureCode);
        Assert.Null(root.DiscoveryCompletedAtUtc);
        Assert.Null(root.NextDiscoveryReviewAtUtc);
        Assert.Throws<InvalidOperationException>(() => root.MarkCoreReady(Now.AddSeconds(30)));
    }

    [Fact]
    public void R2CapacityBoundsAndFinalExhaustionPreserveTheOriginalDeadline()
    {
        var root = Root();
        Assert.Equal(DictionaryQueryCapacity.LimitsVersion, root.LimitsVersion);
        for (var page = 1; page <= 16; page++)
            root.AcceptPage(page, page == 16, page * 4, Now.AddSeconds(page + 1));
        Assert.Equal(DictionaryQueryDiscoveryState.Exhausted, root.DiscoveryState);
        Assert.Equal(17, root.NextPageNumber);
        Assert.Null(root.LastFailureCode);
        Assert.Equal(Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), root.ExpiresAtUtc);
        Assert.Throws<InvalidOperationException>(() => root.AcceptPage(17, true, 64, Now.AddSeconds(30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DictionaryQueryPage(Guid.NewGuid(), 17, Now));
        Assert.Equal(16, new DictionaryQueryPage(Guid.NewGuid(), 16, Now).PageNumber);
        Assert.Throws<ArgumentOutOfRangeException>(() => new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(),
            65, "candidate_1", "gehen", "verb", LexicalEntryKind.Word,
            "de-verb-lexical-identity-v1", "simple", Now));
        Assert.Equal(400, DictionaryQueryCapacity.MaximumRetainedJobs);
        Assert.Equal(1200, DictionaryQueryCapacity.MaximumRetainedAttempts);
    }

    [Theory]
    [InlineData("lexiloop-ai-query-operation-limits-v3")]
    [InlineData("lexiloop-ai-query-operation-limits-v3-r2")]
    [InlineData("lexiloop-ai-query-operation-limits-v3-r3")]
    public void HistoricalRootCannotDispatchMutateOrRequestOptionalButCanClose(string limitsVersion)
    {
        var root = Root();
        typeof(DictionaryQueryOperation).GetProperty(nameof(root.LimitsVersion))!
            .SetValue(root, limitsVersion);
        typeof(DictionaryQueryOperation).GetProperty(nameof(root.ExpiresAtUtc))!
            .SetValue(root, Now.AddSeconds(900));
        Assert.Throws<InvalidOperationException>(() => root.Start(Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => root.AcceptPage(1, true, 1, Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => root.RequestOptional(Now.AddSeconds(2)));
        root.Close(Now.AddSeconds(2), "cancelled");
        Assert.Equal(limitsVersion, root.LimitsVersion);
        Assert.Equal(DictionaryQueryExecutionState.Closed, root.ExecutionState);
        Assert.Equal(Now.AddSeconds(900), root.ExpiresAtUtc);
    }

    [Fact]
    public void OptionalWindowIsCappedByTheOriginalRootExpiry()
    {
        var root = Root();
        root.PublishMember(Now.AddSeconds(2));
        root.AcceptPage(1, true, 1, Now.AddSeconds(3));
        root.MarkCoreReady(Now.AddSeconds(4));
        root.Close(Now.AddSeconds(5));
        root.RequestOptional(Now.AddSeconds(4000));
        Assert.Equal(Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), root.OptionalDeadlineAtUtc);
        Assert.Equal(Now.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds), root.ExpiresAtUtc);
        Assert.Throws<InvalidOperationException>(() => root.RequestOptional(Now.AddSeconds(4001)));
    }

    [Theory]
    [InlineData(false, 3, 0)]
    [InlineData(false, 4, 1)]
    [InlineData(true, 0, 1)]
    [InlineData(true, 4, 1)]
    public void NonAdvancingOrOverfullPagesCannotCommit(bool exhausted, int novel, int duplicates)
    {
        var page = new DictionaryQueryPage(Guid.NewGuid(), 1, Now);
        Assert.Throws<InvalidOperationException>(() => page.Commit(exhausted, novel, duplicates, null, Now));
        Assert.Equal(DictionaryQueryPageState.Pending, page.State);
        Assert.Null(page.CommittedAtUtc);
    }

    [Fact]
    public void FinalMixedPageAndEmptyExhaustionAreExplicit()
    {
        var page = new DictionaryQueryPage(Guid.NewGuid(), 1, Now);
        page.Commit(true, 2, 2, null, Now);
        Assert.Equal("exhausted", page.Continuation);
        Assert.Equal(2, page.DuplicateCount);
        var empty = new DictionaryQueryPage(Guid.NewGuid(), 2, Now);
        empty.Commit(true, 0, 0, null, Now);
        Assert.Equal(DictionaryQueryPageState.Committed, empty.State);
    }

    [Fact]
    public void UnsupportedCandidatesAreRetainedWithoutVerbIdentityOrBinding()
    {
        var candidate = new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(), 1, "candidate_1",
            "Haus", "noun", LexicalEntryKind.Word, null, null, Now);
        Assert.Equal(DictionaryQueryCandidateState.Unsupported, candidate.State);
        Assert.Throws<InvalidOperationException>(() => candidate.Bind(Guid.NewGuid(), Now));
        Assert.Throws<ArgumentException>(() => new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(), 2,
            "candidate_2", "Haus", "noun", LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", Now));
    }

    [Fact]
    public void CandidateCannotBecomeUsableOrChangeCanonicalOwnerWithoutBinding()
    {
        var candidate = new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(), 1, "candidate_1",
            "gehen", "verb", LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", Now);
        Assert.Throws<InvalidOperationException>(() => candidate.MarkUsable(Now));
        var owner = Guid.NewGuid();
        candidate.Bind(owner, Now);
        Assert.Throws<InvalidOperationException>(() => candidate.Bind(Guid.NewGuid(), Now));
        candidate.MarkUsable(Now);
        Assert.Equal(owner, candidate.WordLexemeId);
    }

    [Fact]
    public void UnknownBillingRetainsReservationAndAllowsOnlyOneTrustworthySettlement()
    {
        var attempt = new DictionaryQueryAttempt(Guid.NewGuid(), Guid.NewGuid(), DictionaryQueryRequestKind.Generation,
            1, Guid.NewGuid(), 100, 200, 0.01m, "configured-model", "approved-rate-policy", Now);
        attempt.Dispatch(Now);
        attempt.MarkUnknown("unknown_billing");
        Assert.Equal(0.01m, attempt.ReservedUsd);
        Assert.Null(attempt.ActualUsd);
        Assert.Throws<InvalidOperationException>(() => attempt.CancelBeforeDispatch(Now));
        attempt.SettleGeneration(90, 120, 20, 0.005m, Now.AddSeconds(1));
        Assert.Equal(0.01m, attempt.ReservedUsd);
        Assert.Equal(0.005m, attempt.ActualUsd);
        Assert.Throws<InvalidOperationException>(() => attempt.SettleGeneration(90, 120, 20, 0.005m, Now.AddSeconds(2)));
    }

    [Fact]
    public void CancelledPreparedAttemptHasNoInferredBilledUsage()
    {
        var attempt = new DictionaryQueryAttempt(Guid.NewGuid(), Guid.NewGuid(), DictionaryQueryRequestKind.InputCount,
            1, null, null, 0, 0, "configured-model", "approved-rate-policy", Now);
        attempt.CancelBeforeDispatch(Now);
        Assert.Equal(DictionaryQueryAttemptState.Cancelled, attempt.State);
        Assert.Null(attempt.DispatchedAtUtc);
        Assert.Null(attempt.ActualUsd);
    }

    [Fact]
    public void JobDeadlineCannotBeExtendedOrWorkOwnedByAWaitingObserver()
    {
        var job = new DictionaryQueryJob(Guid.NewGuid(), DictionaryQueryJobPurpose.Discovery,
            DictionaryAiStage.QueryResolution, "lexiloop-ai-query-discovery-page-v3",
            Guid.NewGuid(), null, null, Now);
        job.WaitForExternal();
        Assert.Null(job.WorkItemId);
        job.Acquire(Guid.NewGuid(), "{}", Now.AddSeconds(1), Now.AddSeconds(900));
        Assert.Equal(Now.AddSeconds(61), job.DeadlineAtUtc);
        Assert.Throws<InvalidOperationException>(() => job.WaitForExternal());
        Assert.Throws<InvalidOperationException>(() => job.Acquire(Guid.NewGuid(), "{}", Now.AddSeconds(30), Now.AddSeconds(900)));
    }

    [Fact]
    public void DirectedRolesUnicodeAndContextBoundsAreValidated()
    {
        var language = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new DictionaryQueryOperation("gehen", language, language,
            language, Guid.NewGuid(), "{}", Now, Now));
        Assert.Throws<ArgumentException>(() => new DictionaryQueryOperation(new string('a', 257), language,
            language, Guid.NewGuid(), Guid.NewGuid(), "{}", Now, Now));
        Assert.Throws<ArgumentException>(() => new DictionaryQueryOperation("gehen", language,
            language, Guid.NewGuid(), Guid.NewGuid(), "[]", Now, Now));
        Assert.Throws<ArgumentException>(() => Root().Close(Now.AddSeconds(2), "unbounded exception text"));
    }

    [Theory]
    [InlineData("candidate_1\n")]
    [InlineData("candidate_1\r\n")]
    [InlineData("1candidate")]
    [InlineData("candidate-1")]
    [InlineData("candidate 1")]
    public void CandidateReferencesCannotEscapeTheOpaqueIdentifierBoundary(string reference)
    {
        Assert.Throws<ArgumentException>(() => new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(), 1,
            reference, "gehen", "verb", LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", Now));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedOrBlockedCandidateCannotResumeByRebindingOrMarkingUsable(bool blocked)
    {
        var candidate = new DictionaryQueryCandidate(Guid.NewGuid(), Guid.NewGuid(), 1, "candidate_1",
            "gehen", "verb", LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", Now);
        var owner = Guid.NewGuid();
        candidate.Bind(owner, Now);
        candidate.Fail(blocked ? "pending_review" : "provider_unavailable", blocked, Now);
        Assert.Throws<InvalidOperationException>(() => candidate.Bind(owner, Now.AddSeconds(1)));
        Assert.Throws<InvalidOperationException>(() => candidate.MarkUsable(Now.AddSeconds(1)));
        Assert.Equal(blocked ? DictionaryQueryCandidateState.Blocked : DictionaryQueryCandidateState.Failed, candidate.State);
    }

    [Fact]
    public void ExhaustedDiscoveryCannotAcceptASecondPage()
    {
        var root = Root();
        root.AcceptPage(1, true, 1, Now.AddSeconds(2));
        Assert.Throws<InvalidOperationException>(() => root.AcceptPage(2, true, 2, Now.AddSeconds(3)));
        Assert.Equal(2, root.NextPageNumber);
        Assert.Equal(Now.AddSeconds(2), root.DiscoveryCompletedAtUtc);
    }

    private static DictionaryQueryOperation Root()
    {
        var learning = Guid.NewGuid();
        return new("gehen", learning, learning, Guid.NewGuid(), Guid.NewGuid(), "{}", Now, Now.AddSeconds(1));
    }
}
