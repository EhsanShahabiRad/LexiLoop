using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Domain.Tests;

public sealed class DictionaryCorrectionTests
{
    private static readonly DateTime Now = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ObservationsRemainPendingImmutableAndBounded()
    {
        var proposal = Create();
        var first = Add(proposal);
        Assert.Equal(DictionaryCorrectionStatus.Pending, proposal.Status);
        Assert.Equal(1, first.RevisionNumber);
        Assert.Null(first.ReturnedModel);
        Assert.Equal(proposal.Id, first.ProposalId);
        Assert.NotEqual(Guid.Empty, first.CaptureId);
        Add(proposal);
        Add(proposal);
        Add(proposal);
        Assert.Throws<InvalidOperationException>(() => Add(proposal));
        Assert.Equal(4, proposal.Revisions.Count);
        Assert.Null(proposal.StaleAtUtc);
    }

    [Fact]
    public void StaleIsNotApprovedAndCannotReceiveNewObservations()
    {
        var proposal = Create();
        Add(proposal);
        proposal.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, Now.AddMinutes(1));
        Assert.Equal(DictionaryCorrectionStatus.Stale, proposal.Status);
        Assert.Equal(Now.AddMinutes(1), proposal.StaleAtUtc);
        Assert.Throws<InvalidOperationException>(() => Add(proposal));
        Assert.Single(proposal.Revisions);
    }

    [Fact]
    public void CaptureIdentityAndMetadataAreValidated()
    {
        var proposal = Create();
        var capture = Guid.NewGuid();
        Add(proposal, capture);
        Assert.Throws<InvalidOperationException>(() => Add(proposal, capture));
        Assert.Throws<ArgumentException>(() => proposal.AddObservation(Guid.NewGuid(), Guid.NewGuid(), "{}",
            "bad provider", "fixture", null, "prompt-v1", "schema-v1", "de-verb-v1", "limits-v1", Now));
        Assert.Single(proposal.Revisions);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("")]
    public void InvalidBaseObjectsAreRejected(string value) =>
        Assert.ThrowsAny<Exception>(() => new DictionaryCorrectionProposal(Guid.NewGuid(), Guid.NewGuid(),
            DictionaryCorrectionOperationKind.CoreCoverage, value, Now));

    [Fact]
    public void JsonAndUtcBoundsAreEnforced()
    {
        Assert.Throws<ArgumentException>(() => new DictionaryCorrectionProposal(Guid.NewGuid(), Guid.NewGuid(),
            DictionaryCorrectionOperationKind.CoreCoverage, "{\"value\":\"" + new string('a', 131072) + "\"}", Now));
        Assert.Throws<ArgumentException>(() => new DictionaryCorrectionProposal(Guid.NewGuid(), Guid.NewGuid(),
            DictionaryCorrectionOperationKind.CoreCoverage, "{}", DateTime.SpecifyKind(Now, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>(() => new DictionaryCorrectionProposal(Guid.Empty, Guid.NewGuid(),
            DictionaryCorrectionOperationKind.CoreCoverage, "{}", Now));
        var proposal = Create();
        Assert.Throws<ArgumentException>(() => proposal.AddObservation(Guid.NewGuid(), Guid.NewGuid(),
            "{\"value\":\"" + new string('a', 65536) + "\"}", "fixture", "fixture", null,
            "prompt-v1", "schema-v1", "de-verb-v1", "limits-v1", Now));
    }

    private static DictionaryCorrectionProposal Create() =>
        new(Guid.NewGuid(), Guid.NewGuid(), DictionaryCorrectionOperationKind.CoreCoverage, "{}", Now);

    private static DictionaryCorrectionProposalRevision Add(DictionaryCorrectionProposal proposal, Guid? capture = null) =>
        proposal.AddObservation(capture ?? Guid.NewGuid(), Guid.NewGuid(), "{}", "fixture", "fixture", null,
            "prompt-v1", "schema-v1", "de-verb-v1", "limits-v1", Now);
}
