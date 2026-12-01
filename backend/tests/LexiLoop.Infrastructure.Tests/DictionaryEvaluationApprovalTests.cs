using System.Text.Json;
using LexiLoop.Infrastructure.Dictionary.Evaluation;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryEvaluationApprovalTests
{
    [Fact]
    public void ThreeRepetitionsHaveSeparateCapsWithinOneConservativeEurApproval()
    {
        var approval = Approval();
        using var journal = Open(approval);
        Assert.Equal(3.5m, journal.Current.MaximumUsd);
        for (var repetition = 1; repetition <= 3; repetition++)
        {
            var budget = journal.BeginRepetition(repetition);
            Assert.True(budget.MaximumUsd <= 3.5m / 3);
            journal.CompleteRepetition(budget.Current, true);
        }
        Assert.Equal(3, journal.Current.CompletedRepetitions);
        Assert.Equal(0, journal.Current.SettledUsd);
        Assert.Equal(3.5m, journal.BeginActivation().MaximumUsd);
    }

    [Fact]
    public void InterruptedAllocationCannotBeRefundedOrRestartedAsAFreshBudget()
    {
        var approval = Approval();
        var reference = Reference();
        var path = Path.Combine(Path.GetTempPath(), "lexiloop-approval-tests", Guid.NewGuid() + ".jsonl");
        using (var journal = new DictionaryEvaluationApprovalJournal(path, approval, reference, DateTime.UtcNow))
            journal.BeginRepetition(1);
        Assert.Throws<InvalidOperationException>(() =>
            new DictionaryEvaluationApprovalJournal(path, approval, reference, DateTime.UtcNow));
    }

    [Fact]
    public void KnownFailedRunStopsFurtherRepetitionsAndActivation()
    {
        using var journal = Open(Approval());
        var budget = journal.BeginRepetition(1);
        journal.CompleteRepetition(budget.Current, false);
        Assert.Throws<InvalidOperationException>(() => journal.BeginRepetition(2));
        Assert.Throws<InvalidOperationException>(() => journal.BeginActivation());
    }

    [Fact]
    public void UnknownBillingRetainsTheWholeRunAllocation()
    {
        using var journal = Open(Approval());
        var budget = journal.BeginRepetition(1);
        budget.Abandon(budget.Reserve(100, 100));
        Assert.Throws<InvalidOperationException>(() => journal.CompleteRepetition(budget.Current, false));
        Assert.True(journal.Current.Stopped);
        Assert.Equal(budget.MaximumUsd, journal.Current.ActiveMaximumUsd);
    }

    [Theory]
    [InlineData("budget")]
    [InlineData("old_fx")]
    [InlineData("future_fx")]
    [InlineData("source")]
    [InlineData("operator")]
    [InlineData("runs")]
    public void UnapprovedAmountsOldConversionsAndMissingControlsAreRejected(string failure)
    {
        var approval = Approval();
        approval = failure switch
        {
            "budget" => approval with { MaximumEur = 5.01m },
            "old_fx" => approval with { FxDate = approval.FxDate.AddDays(-8) },
            "future_fx" => approval with { FxDate = approval.FxDate.AddDays(1) },
            "source" => approval with { FxSourceUrl = "https://example.invalid/rate" },
            "operator" => approval with { OperatorControlsConfirmed = false },
            _ => approval with { Repetitions = 4 }
        };
        Assert.Throws<InvalidOperationException>(() => approval.Validate(DateTime.UtcNow));
    }

    [Fact]
    public void ChangedReferenceAndConcurrentWritersCannotReuseTheApproval()
    {
        var approval = Approval();
        var reference = Reference();
        var path = Path.Combine(Path.GetTempPath(), "lexiloop-approval-tests", Guid.NewGuid() + ".jsonl");
        using (var journal = new DictionaryEvaluationApprovalJournal(path, approval, reference, DateTime.UtcNow))
            Assert.Throws<IOException>(() => new DictionaryEvaluationApprovalJournal(path, approval, reference, DateTime.UtcNow));
        Assert.Throws<InvalidOperationException>(() =>
            new DictionaryEvaluationApprovalJournal(path, approval, reference + "\n", DateTime.UtcNow));
    }

    private static DictionaryEvaluationApproval Approval() => new(Guid.NewGuid(), 5, 3,
        DateOnly.FromDateTime(DateTime.UtcNow), 1m,
        "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml", true);

    private static string Reference() => JsonSerializer.Serialize(SyntheticEvaluationReference.Create(), DictionaryEvaluationReferences.Json);

    private static DictionaryEvaluationApprovalJournal Open(DictionaryEvaluationApproval approval) =>
        new(Path.Combine(Path.GetTempPath(), "lexiloop-approval-tests", Guid.NewGuid() + ".jsonl"),
            approval, Reference(), DateTime.UtcNow);
}

