using System.Reflection;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LexiLoop.Infrastructure.Tests;

public sealed class SchemaFoundationMigrationTests
{
    [Fact]
    public void Up_CreatesTargetTablesIndexesAndConservativeBackfill()
    {
        var operations = BuildOperations("Up");
        var tables = operations.OfType<CreateTableOperation>().ToDictionary(table => table.Name);
        var indexes = operations.OfType<CreateIndexOperation>().ToArray();
        var sql = operations.OfType<SqlOperation>().Select(operation => operation.Sql).ToArray();

        Assert.Equal(2, tables.Count);
        Assert.Equal(15, tables["dictionary_component_states"].Columns.Count);
        Assert.Equal(22, tables["dictionary_ai_work_items"].Columns.Count);
        Assert.Equal(13, indexes.Length);

        Assert.Contains(indexes, index =>
            index.Table == "dictionary_component_states"
            && index.IsUnique
            && index.Columns.SequenceEqual(["word_sense_id", "reference_language_id", "component_type"])
            && index.Filter == "\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL");
        Assert.Contains(indexes, index =>
            index.Table == "dictionary_ai_work_items"
            && index.IsUnique
            && index.Columns.SequenceEqual(["operation_key"])
            && index.Filter == "\"status\" IN ('pending', 'in_progress')");

        Assert.Equal(2, sql.Length);
        var backfillStatements = sql
            .Where(statement => statement.Contains("legacy-import-v1", StringComparison.Ordinal))
            .ToArray();
        var backfillSql = Assert.Single(backfillStatements);
        Assert.Contains("'unreviewed'", backfillSql);
        Assert.Contains("'partial'", backfillSql);
        Assert.Contains("'missing'", backfillSql);
        Assert.Contains("ON CONFLICT DO NOTHING", backfillSql);
        Assert.DoesNotContain("INSERT INTO dictionary_ai_work_items", backfillSql);
    }

    [Fact]
    public void Down_RemovesFoundationAndRestoresPreviousIndexes()
    {
        var operations = BuildOperations("Down");
        var droppedTables = operations.OfType<DropTableOperation>().Select(table => table.Name).ToArray();
        var restoredIndexes = operations.OfType<CreateIndexOperation>().ToArray();

        Assert.Equal(["dictionary_ai_work_items", "dictionary_component_states"], droppedTables);
        Assert.Equal(3, restoredIndexes.Length);
        Assert.All(restoredIndexes, index => Assert.False(index.IsUnique));
        Assert.Contains(restoredIndexes, index =>
            index.Table == "word_lexemes"
            && index.Columns.SequenceEqual(["word_id", "lexeme_key"]));
        Assert.Contains(restoredIndexes, index =>
            index.Table == "word_senses"
            && index.Columns.SequenceEqual(["word_lexeme_id", "sense_key"]));
    }

    private static IReadOnlyList<MigrationOperation> BuildOperations(string methodName)
    {
        var migration = new AddDictionaryAiSchemaFoundation();
        var method = typeof(AddDictionaryAiSchemaFoundation).GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");

        method.Invoke(migration, [builder]);
        return builder.Operations;
    }
}
