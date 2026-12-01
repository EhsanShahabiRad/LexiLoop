using System.Collections.Concurrent;
using System.Data.Common;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryPostgresFactAttribute : FactAttribute
{
    public DictionaryPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_TEST_PORT") != "55479")
        {
            Skip = "Requires the explicitly isolated LexiLoop PostgreSQL test cluster on loopback port 55479.";
        }
    }
}

public sealed class DictionaryPostgresTheoryAttribute : TheoryAttribute
{
    public DictionaryPostgresTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_TEST_PORT") != "55479")
        {
            Skip = "Requires the explicitly isolated LexiLoop PostgreSQL test cluster on loopback port 55479.";
        }
    }
}

internal sealed class DictionaryRuntimeTestDatabase
{
    internal readonly TestClock Clock = new();
    internal readonly FaultInterceptor Fault = new();
    internal DbContextOptions<LexiLoopDbContext> Options { get; private set; } = null!;
    internal static DictionaryResolutionRequest Request => new("gehen", "de", "de", "en");
    internal static DictionaryAiQueryResolutionCandidate Candidate => new("gehen", "verb", "word", "headword", "gehen");

    internal static async Task<DictionaryRuntimeTestDatabase> CreateAsync()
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
        var result = new DictionaryRuntimeTestDatabase();
        result.Options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql(configuration.ConnectionString).AddInterceptors(result.Fault).Options;
        await using var db = result.Open();
        await db.Database.MigrateAsync();
        var tableCount = await db.Database.SqlQueryRaw<int>(
            """SELECT count(*)::integer AS "Value" FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '__EFMigrationsHistory'""").SingleAsync();
        Assert.Equal(30, tableCount);
        return result;
    }

    internal LexiLoopDbContext Open() => new(Options);

    internal RuntimeRig Rig(bool enabled = true) => new(this, enabled);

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

    internal sealed class RuntimeRig : IDisposable
    {
        private readonly LexiLoopDbContext db;
        internal readonly EfDictionaryAiRuntimeStore Store;
        internal readonly FakeStages Stages;
        internal readonly DictionaryAiCoordinator Coordinator;
        internal readonly DictionaryResolutionService Service;

        internal RuntimeRig(DictionaryRuntimeTestDatabase database, bool enabled)
        {
            db = database.Open();
            Store = new(database.Options, database.Clock);
            Stages = new(Store);
            var canonical = new EfDictionaryLookupService(db, new FakeCurrentUserService());
            Coordinator = new(Store, canonical, Stages, Stages, Stages, Stages, Stages, Stages, database.Clock, new(enabled));
            Service = new(canonical, database.Clock, new(256, "de-verb-v1"), Coordinator);
        }

        public void Dispose() => db.Dispose();
    }

    internal sealed class FaultInterceptor : DbCommandInterceptor
    {
        internal string? FailAfterTable;
        internal string? FailAfterUpdate;

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (FailAfterUpdate is not null && command.CommandText.Replace("\"","").Contains("UPDATE " + FailAfterUpdate, StringComparison.Ordinal))
            {
                FailAfterUpdate = null;
                throw new InvalidOperationException("Injected failure after an owned update group.");
            }

            return ValueTask.FromResult(result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (FailAfterTable is not null && command.CommandText.Replace("\"","").Contains("INSERT INTO " + FailAfterTable, StringComparison.Ordinal))
            {
                FailAfterTable = null;
                result.Dispose();
                throw new InvalidOperationException("Injected failure after an owned write group.");
            }

            return ValueTask.FromResult(result);
        }
    }

    internal sealed class FakeStages(EfDictionaryAiRuntimeStore store) :
        IDictionaryAiQueryResolutionProvider, IDictionaryAiSenseInventoryProvider, IDictionaryAiTranslationCompletionProvider,
        IDictionaryAiGrammarProvider, IDictionaryAiLexicalRelationsProvider, IDictionaryAiPronunciationProvider
    {
        internal readonly ConcurrentQueue<string> Calls = new();
        internal string? FailStage;
        internal Func<Task>? BeforeQuery;
        internal Func<Task>? BeforeTranslation;

        private async Task RecordAsync(DictionaryAiWorkScope scope, CancellationToken token)
        {
            var permit = await store.GetPermitAsync(scope, token) ?? throw new DictionaryAiProviderException("work_not_owned");
            await store.RecordAttemptAsync(scope, permit, token);
            Calls.Enqueue(scope.Stage);
            if (FailStage == scope.Stage)
            {
                throw new DictionaryAiProviderException("provider_unavailable");
            }
        }

        public async Task<DictionaryAiQueryResolutionResult> ResolveAsync(DictionaryAiQueryResolutionRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", null), cancellationToken);
            if (BeforeQuery is not null)
            {
                await BeforeQuery();
            }

            return new(request.SchemaVersion, request.Stage, "completed", new("word",
                [new("gehen", "verb", "word", request.QueryLanguage == "en" ? "reference_translation"
                    : request.QueryText == "gehen" ? "headword" : "inflected_form", request.QueryText)]), [], null);
        }

        public async Task<DictionaryAiSenseInventoryResult> ReviewAsync(DictionaryAiSenseInventoryRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.LexemeRef), cancellationToken);
            return new(request.SchemaVersion, request.Stage, "completed",
                new(request.ExistingData.Senses.Select(item => item.Reference).ToArray(),
                    [new("sich bewegen", "de", null, null, null)]), [], null);
        }

        public async Task<DictionaryAiTranslationCompletionResult> CompleteAsync(DictionaryAiTranslationCompletionRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.LexemeRef), cancellationToken);
            if (BeforeTranslation is not null)
            {
                await BeforeTranslation();
            }

            var accepted = request.ExistingData.Senses.SelectMany(item => item.Translations).Select(item => item.Reference).ToArray();
            return new(request.SchemaVersion, request.Stage, "completed",
                new(accepted, request.ExistingData.Senses.Where(item => item.Translations.Count == 0).Select(item =>
                    new DictionaryAiNewTranslation(item.Reference, "go", "en", null, null,
                        new("go", "verb", "word", [new("going", "present_participle")]))).ToArray()),
                [], null);
        }

        public async Task<DictionaryAiGrammarResult> EnrichAsync(DictionaryAiGrammarRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.Lexeme.LexemeRef), cancellationToken);
            return new(request.SchemaVersion, request.Stage, "completed",
                new(request.ExistingData.Forms.Select(item => item.Reference).ToArray(),
                    request.ExistingData.GrammarProfiles.Select(item => item.Reference).ToArray(),
                    request.ExistingData.Forms.Any(item => item.Form.FormText == "ging") ? [] : [new("ging", "preterite", null, null, null, null)],
                    new(request.ExistingData.GrammarProfiles.Any(item => item.Data.Classification.Count > 0)
                        ? [] : [new("conjugation_class", "known", ["strong"], null)], [], [], [])), [], null);
        }

        public async Task<DictionaryAiLexicalRelationsResult> EnrichAsync(DictionaryAiLexicalRelationsRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.Lexeme.LexemeRef), cancellationToken);
            return new(request.SchemaVersion, request.Stage, "completed", new(request.ExistingData.Lexeme.Senses.SelectMany(sense =>
                new[] { "synonym", "antonym" }.Select(type => new DictionaryAiRelationAssessment(sense.Reference, type, "assessed",
                    request.ExistingData.Relations.Where(item => item.SenseRef == sense.Reference && item.RelationType == type)
                        .Select(item => item.Reference).ToArray(), type == "synonym"
                        && !request.ExistingData.Relations.Any(item => item.SenseRef == sense.Reference && item.RelationType == type)
                            ? [new("laufen", "de", null, null)] : []))).ToArray()), [], null);
        }

        public async Task<DictionaryAiPronunciationResult> EnrichAsync(DictionaryAiPronunciationRequest request, CancellationToken cancellationToken = default)
        {
            await RecordAsync(new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.Lexeme.LexemeRef), cancellationToken);
            return new(request.SchemaVersion, request.Stage, "completed",
                new(request.ExistingData.Pronunciations.Select(item => item.Reference).ToArray(),
                    request.ExistingData.Pronunciations.Any(item => item.FormRef is null) ? []
                        : [new(null, "gehen", "de", "[ˈɡeːən]", null, null, null)]), [], null);
        }
    }
}
