using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OriginalQualityTemporaryFactAttribute : FactAttribute
{
    public OriginalQualityTemporaryFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_QUALITY_TEMP_POSTGRES") != "1")
            Skip = "Requires explicit original-local PostgreSQL opt-in; only transaction-local temporary tables are written.";
    }
}

public sealed class DictionaryCoreQualityTemporaryPostgresTests
{
    [OriginalQualityTemporaryFact]
    public async Task SecondCountAndBoundedPrivateEvidenceWorkWithoutAlteringOriginalSchemaOrRows()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend/src/LexiLoop.Api")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var api = Path.Combine(directory.FullName, "backend/src/LexiLoop.Api");
        var configuration = new ConfigurationBuilder().SetBasePath(api).AddJsonFile("appsettings.json", true)
            .AddJsonFile("appsettings.Development.json", true).AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration, api);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>();
        var settings = new NpgsqlConnectionStringBuilder(context.Database.GetConnectionString());
        Assert.Contains(settings.Host, new[] { "localhost", "127.0.0.1", "::1" });
        Assert.Equal(5432, settings.Port);
        Assert.False(settings.Database?.StartsWith("lexiloop_eval_", StringComparison.Ordinal) == true);
        var model = context.GetService<IDesignTimeModel>().Model;
        var shape = model.FindEntityType(typeof(DictionaryQueryAttempt))!.GetCheckConstraints()
            .Single(item => item.Name == "CK_dqa_shape").Sql;
        var evidenceCheck = model.FindEntityType(typeof(DictionaryQueryJob))!.GetCheckConstraints()
            .Single(item => item.Name == "CK_dqj_context").Sql;
        await using var connection = new NpgsqlConnection(context.Database.GetConnectionString());
        using var bounded = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = bounded.Token;
        await connection.OpenAsync(token);
        var originalShape = await Scalar("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid='public.dictionary_query_attempts'::regclass AND conname='CK_dqa_shape'");
        var originalRows = await Scalar("SELECT (SELECT count(*) FROM public.word_senses)::text || ':' || (SELECT count(*) FROM public.sense_translations)::text");
        await using (var tx = await connection.BeginTransactionAsync(token))
        {
            await Execute("""
                CREATE TEMP TABLE quality_attempts_probe
                (LIKE public.dictionary_query_attempts INCLUDING ALL) ON COMMIT DROP
                """);
            await Execute("ALTER TABLE pg_temp.quality_attempts_probe DROP CONSTRAINT \"CK_dqa_shape\"");
            await Execute("ALTER TABLE pg_temp.quality_attempts_probe ADD CONSTRAINT \"CK_dqa_shape\" CHECK (" + shape + ")");
            await Execute("CREATE TEMP TABLE quality_context_probe (context_json jsonb CHECK (" + evidenceCheck + ")) ON COMMIT DROP");
            var operation = Guid.NewGuid();
            var job = Guid.NewGuid();
            var count = Guid.NewGuid();
            await InsertCount(count, 2);
            await Execute("""
                UPDATE pg_temp.quality_attempts_probe SET state='dispatching',dispatched_at_utc=@now WHERE id=@id
                """, ("now", DateTime.UtcNow), ("id", count));
            await Execute("""
                UPDATE pg_temp.quality_attempts_probe SET state='settled',settled_at_utc=@now,counted_input_tokens=100,actual_usd=0 WHERE id=@id
                """, ("now", DateTime.UtcNow), ("id", count));
            await Execute("""
                INSERT INTO pg_temp.quality_attempts_probe
                (id,operation_id,job_id,request_kind,attempt_number,state,count_attempt_id,counted_input_tokens,
                 reserved_input_tokens,reserved_output_tokens,reserved_usd,model_code,rate_policy_version,created_at_utc)
                VALUES (@id,@operation,@job,'generation',2,'prepared',@count,100,100,8192,0.01,'fixture',@policy,@now)
                """, ("id", Guid.NewGuid()), ("operation", operation), ("job", job), ("count", count),
                ("policy", DictionaryAiCoreQualityContract.LimitsVersion), ("now", DateTime.UtcNow));
            await Reject(() => InsertCount(Guid.NewGuid(), 3), PostgresErrorCodes.CheckViolation);
            await Reject(() => InsertCount(Guid.NewGuid(), 2), PostgresErrorCodes.UniqueViolation);
            await Reject(() => Execute("""
                UPDATE pg_temp.quality_attempts_probe SET attempt_number=3 WHERE request_kind='generation'
                """), PostgresErrorCodes.CheckViolation);
            var evidence = JsonSerializer.Serialize(new
            {
                schemaVersion = "lexiloop-query-job-context-v3",
                request = new { schemaVersion = "lexiloop-ai-core-coverage-v3" },
                qualityGate = new { state = "review", candidate = new { text = "English labeled de" },
                    verification = new { verdict = "reject", reason = "wrong_language" } }
            });
            await using (var command = new NpgsqlCommand("INSERT INTO pg_temp.quality_context_probe VALUES (@context)", connection, tx))
            {
                command.Parameters.Add("context", NpgsqlDbType.Jsonb).Value = evidence;
                await command.ExecuteNonQueryAsync(token);
            }
            var read = await Scalar("SELECT context_json->'qualityGate'->>'state' FROM pg_temp.quality_context_probe");
            Assert.Equal("review", read);
            Assert.Equal("2", await Scalar("SELECT count(*)::text FROM pg_temp.quality_attempts_probe"));
            await tx.RollbackAsync(token);

            Task<int> InsertCount(Guid id, int number) => Execute("""
                INSERT INTO pg_temp.quality_attempts_probe
                (id,operation_id,job_id,request_kind,attempt_number,state,reserved_input_tokens,reserved_output_tokens,
                 reserved_usd,model_code,rate_policy_version,created_at_utc)
                VALUES (@id,@operation,@job,'input_count',@number,'prepared',0,0,0,'fixture',@policy,@now)
                """, ("id", id), ("operation", operation), ("job", job), ("number", number),
                    ("policy", DictionaryAiCoreQualityContract.LimitsVersion), ("now", DateTime.UtcNow));
            async Task Reject(Func<Task<int>> action, string code)
            {
                await tx.SaveAsync("quality_negative", token);
                var error = await Assert.ThrowsAsync<PostgresException>(action);
                Assert.Equal(code, error.SqlState);
                await tx.RollbackAsync("quality_negative", token);
            }
        }
        Assert.Equal(originalShape, await Scalar("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid='public.dictionary_query_attempts'::regclass AND conname='CK_dqa_shape'"));
        Assert.Equal(originalRows, await Scalar("SELECT (SELECT count(*) FROM public.word_senses)::text || ':' || (SELECT count(*) FROM public.sense_translations)::text"));
        Assert.Equal("0", await Scalar("SELECT count(*)::text FROM pg_class WHERE relnamespace=pg_my_temp_schema() AND relname IN ('quality_attempts_probe','quality_context_probe')"));

        async Task<int> Execute(string sql, params (string Name, object Value)[] values)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            foreach (var value in values) command.Parameters.AddWithValue(value.Name, value.Value);
            return await command.ExecuteNonQueryAsync(token);
        }
        async Task<string> Scalar(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            return Convert.ToString(await command.ExecuteScalarAsync(token))!;
        }
    }
}

