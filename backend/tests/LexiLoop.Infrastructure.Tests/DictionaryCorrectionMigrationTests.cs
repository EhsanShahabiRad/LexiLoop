using System.Reflection;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCorrectionMigrationTests
{
    [Fact]
    public void UpIsAdditiveAndMatchesTheApprovedCaptureSchema()
    {
        var operations = Operations("Up");
        var tables = operations.OfType<CreateTableOperation>().ToDictionary(item => item.Name);
        Assert.Equal(2, tables.Count);
        Assert.Equal(11, tables["dictionary_correction_proposals"].Columns.Count);
        Assert.Equal(14, tables["dictionary_correction_proposal_revisions"].Columns.Count);
        Assert.Equal(7, tables["dictionary_correction_proposals"].CheckConstraints.Count);
        Assert.Equal(10, tables["dictionary_correction_proposal_revisions"].CheckConstraints.Count);
        Assert.Equal(4, tables.Values.Sum(item => item.ForeignKeys.Count));
        Assert.Equal(6, operations.OfType<CreateIndexOperation>().Count());
        Assert.All(operations, item => Assert.True(item is CreateTableOperation or CreateIndexOperation));
        var active = Assert.Single(operations.OfType<CreateIndexOperation>(), item => item.Filter is not null);
        Assert.True(active.IsUnique);
        Assert.Equal("\"status\" = 'pending'", active.Filter);
        Assert.Equal(["word_lexeme_id", "reference_language_id", "operation_kind"], active.Columns);
        var revision = tables["dictionary_correction_proposal_revisions"];
        Assert.Equal(ReferentialAction.SetNull, Assert.Single(revision.ForeignKeys,
            item => item.PrincipalTable == "dictionary_ai_work_items").OnDelete);
        Assert.Equal(ReferentialAction.Restrict, Assert.Single(revision.ForeignKeys,
            item => item.PrincipalTable == "dictionary_correction_proposals").OnDelete);
    }

    [Fact]
    public void DownOnlyRemovesTheNewTablesInDependencyOrder()
    {
        var operations = Operations("Down");
        Assert.Equal(["dictionary_correction_proposal_revisions", "dictionary_correction_proposals"],
            operations.OfType<DropTableOperation>().Select(item => item.Name));
        Assert.Equal(2, operations.Count);
    }

    private static IReadOnlyList<MigrationOperation> Operations(string name)
    {
        var migration = new AddDictionaryCorrectionCapture();
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        typeof(AddDictionaryCorrectionCapture).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);
        return builder.Operations;
    }
}
