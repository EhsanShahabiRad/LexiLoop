using System.Text.Json;
using Npgsql;

namespace LexiLoop.Research.Evaluation;

public static class BenchmarkFixtureVerification
{
    // Initializes only fresh guarded disposable databases. No provider transport may dispatch.
    public static async Task<object> VerifyAsync(BenchmarkApproval template, string journals, CancellationToken token)
    {
        BenchmarkValidation.Plan(template.Plan); template.Target.Validate();
        var providerCalls = 0;
        using var fake = new RefuseTransport(() => Interlocked.Increment(ref providerCalls));
        await using var factory = BenchmarkLiveFactory.CreateSynthetic(template.Plan, template.Mapping, template.Content,
            fake, journals, template.Target);
        var records = new List<object>();
        foreach (var snapshot in template.Plan.Snapshots)
        {
            await using var trial = await factory.CreateAsync("db_only", snapshot, "fixture-" + snapshot.Id, token);
            var results = new List<object>();
            foreach (var test in template.Plan.Cases.Where(c => c.SnapshotId == snapshot.Id))
            {
                var result = await trial.ExecuteAsync(test, token);
                var expected = snapshot.InitialData.Owners;
                var projected = new BenchmarkAnswer(expected.Select(o => o with
                {
                    Senses = o.Senses.Select(s => s with { SourceDefinition = null }).ToArray(),
                    Forms = o.Forms.Where(f => f.Type == "infinitive" || BenchmarkProtocol.Normalize(f.Text) == BenchmarkProtocol.Normalize(test.Query)).ToArray()
                }).ToArray());
                if (Canonical(result.Answer) != Canonical(projected))
                    throw new BenchmarkException("fixture_lookup_mismatch");
                if (result.Failure is not null || result.CacheHit != (expected.Count > 0))
                    throw new BenchmarkException("fixture_usability_mismatch");
                results.Add(new { test.Id, test.Query, result });
            }
            var settings = new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = template.Target.Port,
                Username = "lexiloop_test", Database = trial.State.Storage, Pooling = false, Timeout = 5 };
            await using var connection = new NpgsqlConnection(settings.ConnectionString); await connection.OpenAsync(token);
            await using var command = new NpgsqlCommand("""
                SELECT jsonb_build_object(
                  'user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory'),
                  'users',(SELECT count(*) FROM users),'userMeanings',(SELECT count(*) FROM user_meanings),
                  'collections',(SELECT count(*) FROM collections),'collectionItems',(SELECT count(*) FROM collection_items),
                  'jobs',(SELECT count(*) FROM dictionary_query_jobs),'attempts',(SELECT count(*) FROM dictionary_query_attempts),
                  'words',(SELECT count(*) FROM words),'senses',(SELECT count(*) FROM word_senses),
                  'translations',(SELECT count(*) FROM sense_translations),
                  'definitions',(SELECT count(*) FROM sense_translations WHERE reference_definition_text IS NOT NULL),
                  'sourceDefinitions',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'definition',definition_text)),'[]') FROM word_senses))
                """, connection);
            using var json = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(token))!);
            var state = json.RootElement.Clone();
            foreach (var property in new[] { "users", "userMeanings", "collections", "collectionItems", "jobs", "attempts" })
                if (state.GetProperty(property).GetInt64() != 0) throw new BenchmarkException("fixture_unexpected_rows");
            if ((await trial.CallsAsync(token)).Count != 0) throw new BenchmarkException("fixture_provider_call");
            records.Add(new { snapshot.Id, trial.State, checks = results, database = state });
        }
        if (providerCalls != 0) throw new BenchmarkException("fixture_provider_call");
        return new { version = "lexiloop-fixture-verification-v1", providerCalls, verifiedAtUtc = DateTime.UtcNow,
            target = template.Target, records, measuredBenchmark = false, authorizesPaidRun = false };
    }
    private static string Canonical(BenchmarkAnswer answer) => JsonSerializer.Serialize(answer.Owners
        .OrderBy(o => o.Lemma).ThenBy(o => o.Variant).Select(o => o with
        {
            Senses = o.Senses.Select(s => s with { Translations = s.Translations.OrderBy(t => t.Text).ToArray() })
                .OrderBy(s => JsonSerializer.Serialize(s, BenchmarkProtocol.Json)).ToArray(),
            Forms = o.Forms.OrderBy(f => JsonSerializer.Serialize(f, BenchmarkProtocol.Json)).ToArray()
        }), BenchmarkProtocol.Json);
    private sealed class RefuseTransport(Action dispatched) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { dispatched(); throw new BenchmarkException("fixture_provider_call_forbidden"); }
    }
}
