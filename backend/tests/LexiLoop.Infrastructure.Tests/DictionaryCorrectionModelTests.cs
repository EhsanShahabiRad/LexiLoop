using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCorrectionModelTests
{
    [Fact]
    public void ExactCaptureModelHasOnlyApprovedFieldsIndexesChecksAndDeleteRules()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model = db.GetService<IDesignTimeModel>().Model;
        var proposal = model.FindEntityType(typeof(DictionaryCorrectionProposal))!;
        var revision = model.FindEntityType(typeof(DictionaryCorrectionProposalRevision))!;
        Assert.Equal(13, proposal.GetProperties().Count());
        Assert.Equal(14, revision.GetProperties().Count());
        Assert.Equal(4, proposal.GetIndexes().Count());
        Assert.Equal(3, revision.GetIndexes().Count());
        Assert.Equal(9, proposal.GetCheckConstraints().Count());
        Assert.Equal(10, revision.GetCheckConstraints().Count());
        Assert.Equal(85, model.GetEntityTypes().Sum(entity => entity.GetCheckConstraints().Count()));
        Assert.All(proposal.GetForeignKeys(), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        Assert.Contains(revision.GetForeignKeys(), key =>
            key.Properties.Single().Name == nameof(DictionaryCorrectionProposalRevision.ProposalId)
            && key.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(revision.GetForeignKeys(), key =>
            key.Properties.Single().Name == nameof(DictionaryCorrectionProposalRevision.OriginWorkItemId)
            && key.DeleteBehavior == DeleteBehavior.SetNull);
        Assert.Equal("jsonb", proposal.FindProperty(nameof(DictionaryCorrectionProposal.BaseSnapshot))!.GetColumnType());
        Assert.Equal("jsonb", revision.FindProperty(nameof(DictionaryCorrectionProposalRevision.ProposalPayload))!.GetColumnType());
        Assert.Equal("timestamp with time zone", proposal.FindProperty(nameof(DictionaryCorrectionProposal.CreatedAtUtc))!.GetColumnType());
        Assert.Equal("timestamp with time zone", revision.FindProperty(nameof(DictionaryCorrectionProposalRevision.CreatedAtUtc))!.GetColumnType());
        Assert.Empty(proposal.GetSeedData());
        Assert.Empty(revision.GetSeedData());
        Assert.Null(proposal.FindProperty("UserId"));
        Assert.Null(proposal.FindProperty("QueryText"));
        Assert.Null(revision.FindProperty("LeaseToken"));
        Assert.Null(revision.FindProperty("RawResponse"));
    }

    [Fact]
    public void DesignTimeOfflineModelDoesNotUseEnvironmentOrOpenADatabase()
    {
        using var db = new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        Assert.Contains("Port=1;", db.Database.GetConnectionString());
        Assert.Contains("lexiloop_design_only", db.Database.GetConnectionString());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
