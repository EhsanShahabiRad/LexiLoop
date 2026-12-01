using System.Data.Common;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace LexiLoop.Api.Tests;

public sealed class VerbFlowPostgresFactAttribute : FactAttribute
{
    public VerbFlowPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_TEST_PORT") != "55479")
        {
            Skip = "Requires the explicitly isolated LexiLoop PostgreSQL test cluster on loopback port 55479.";
        }
    }
}

public sealed class VerbFlowPostgresTheoryAttribute : TheoryAttribute
{
    public VerbFlowPostgresTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_TEST_PORT") != "55479")
        {
            Skip = "Requires the explicitly isolated LexiLoop PostgreSQL test cluster on loopback port 55479.";
        }
    }
}

internal sealed class DictionaryVerbFlowDatabase
{
    internal DbContextOptions<LexiLoopDbContext> Options { get; private set; } = null!;
    internal readonly TestClock Clock = new();
    internal readonly FaultInterceptor Fault = new();

    internal static async Task<DictionaryVerbFlowDatabase> CreateAsync()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_TEST_PORT") != "55479")
        {
            throw new InvalidOperationException("Explicit isolated PostgreSQL opt-in is required.");
        }
        var configuration = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = 55479, Username = "lexiloop_test", Database = "postgres",
            IncludeErrorDetail = false, Timeout = 5, CommandTimeout = 10, Pooling = false
        };
        await using var connection = new NpgsqlConnection(configuration.ConnectionString);
        await connection.OpenAsync();
        await using var verify = new NpgsqlCommand("select current_user, current_setting('data_directory'), inet_server_port()", connection);
        await using (var reader = await verify.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("lexiloop_test", reader.GetString(0));
            Assert.EndsWith("/lexiloop-flow-pg-20261124/cluster", reader.GetString(1).Replace('\\', '/'));
            Assert.Equal(55479, reader.GetInt32(2));
        }
        var name = "lexiloop_flow_test_" + Guid.NewGuid().ToString("N");
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await create.ExecuteNonQueryAsync();
        configuration.Database = name;
        var database = new DictionaryVerbFlowDatabase();
        database.Options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql(configuration.ConnectionString).AddInterceptors(database.Fault).Options;
        await using var db = database.Open();
        await db.Database.MigrateAsync();
        var count = await db.Database.SqlQueryRaw<int>(
            """SELECT count(*)::integer AS "Value" FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '__EFMigrationsHistory'""").SingleAsync();
        Assert.Equal(30, count);
        return database;
    }

    internal LexiLoopDbContext Open() => new(Options);

    internal async Task SeedAsync(bool senses = true, bool translations = true)
    {
        await using var db = Open();
        var german = await db.Languages.SingleAsync(item => item.Code == "de");
        var english = await db.Languages.SingleAsync(item => item.Code == "en");
        var part = await db.PartsOfSpeech.SingleAsync(item => item.Code == "verb");
        var word = new Word("gehen", german.Id);
        var lexeme = word.AddLexeme(part.Id);
        if (senses)
        {
            var sense = lexeme.AddSense(german.Id, "sich bewegen");
            if (translations)
            {
                sense.AddTranslation(english.Id, "go");
            }
        }
        db.Words.Add(word);
        await db.SaveChangesAsync();
    }

    internal sealed class TestClock : IDateTimeProvider
    {
        public DateTime UtcNow { get; set; } = DateTime.UtcNow;
    }

    internal sealed class FaultInterceptor : DbCommandInterceptor
    {
        internal string? FailAfterTable;
        internal string? FailAfterUpdate;
        internal int SerializationFailuresRemaining;

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (FailAfterUpdate is not null
                && command.CommandText.Replace("\"", "").Contains("UPDATE " + FailAfterUpdate, StringComparison.Ordinal))
            {
                FailAfterUpdate = null;
                throw new InvalidOperationException("Injected failure after an owned update group.");
            }
            return ValueTask.FromResult(result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (SerializationFailuresRemaining > 0
                && command.CommandText.Replace("\"", "").Contains("INSERT INTO dictionary_ai_work_items", StringComparison.Ordinal))
            {
                Interlocked.Decrement(ref SerializationFailuresRemaining);
                result.Dispose();
                throw new InvalidOperationException("Synthetic EF transient wrapper.",
                    new DbUpdateException("Synthetic serialization conflict.",
                        new PostgresException("Synthetic serialization conflict.", "ERROR", "ERROR", "40001")));
            }
            if (FailAfterTable is not null
                && command.CommandText.Replace("\"", "").Contains("INSERT INTO " + FailAfterTable, StringComparison.Ordinal))
            {
                FailAfterTable = null;
                result.Dispose();
                throw new InvalidOperationException("Injected failure after an owned write group.");
            }
            return ValueTask.FromResult(result);
        }
    }
}
