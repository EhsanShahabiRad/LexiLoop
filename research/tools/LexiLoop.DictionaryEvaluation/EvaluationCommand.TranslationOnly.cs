using System.Text.Json;
using DotNetEnv;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.DictionaryEvaluation;

public static partial class EvaluationCommand
{
    private static async Task<int> ExecuteTranslationOnlyAsync(string[] args)
    {
        try
        {
            if (args.Length < 2) throw new BenchmarkException("translation_arguments_required");
            var directory = Path.GetFullPath(args[1]);
            var root = new DirectoryInfo(directory).Parent?.Parent?.Parent?.Parent?.FullName
                ?? throw new BenchmarkException("experiment_directory_required");
            if (!File.Exists(Path.Combine(root, "AGENTS.md"))
                || Path.GetRelativePath(root, directory).Replace('\\', '/') != "research/experiments/german-verbs-translation-only-v1/without-verifier")
                throw new BenchmarkException("experiment_directory_required");
            var plan = await ReadTranslation<TranslationOnlyPlan>(Path.Combine(directory, "plan.json"));
            using var reference = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root,
                "research/experiments/german-verbs-unseen-evaluation-v1/reference-dataset.json")));
            plan.Validate(reference.RootElement);
            var profiles = await ReadTranslation<TranslationOnlyProfiles>(Path.Combine(directory, "profiles.json"));
            profiles.Producer.Validate(); profiles.Verifier.Validate();
            using var previousProfiles = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root,
                "research/experiments/german-verbs-unseen-evaluation-v1/profiles.json")));
            foreach (var (current, role) in new[] { (profiles.Producer, "content"), (profiles.Verifier, "verification") })
            {
                var previous = previousProfiles.RootElement.GetProperty(role);
                if (current.Model != previous.GetProperty("model").GetString()
                    || current.ReasoningEffort != previous.GetProperty("reasoningEffort").GetString()
                    || current.TimeoutSeconds != previous.GetProperty("timeoutSeconds").GetInt32()
                    || current.MaxOutputTokens != previous.GetProperty("maxOutputTokens").GetInt32())
                    throw new BenchmarkException("test03_model_profile_drift");
            }
            if (profiles.Producer.SendPromptCacheOptions || profiles.Verifier.SendPromptCacheOptions
                || await File.ReadAllTextAsync(Path.Combine(directory, "producer-prompt.txt")) != TranslationOnlyContract.Prompt
                || await File.ReadAllTextAsync(Path.Combine(directory, "paired-verifier-prompt.txt")) != TranslationOnlyContract.VerifierPrompt)
                throw new BenchmarkException("translation_prompt_or_profile_drift");
            if (args[0] == "translation-only-validate")
            {
                Console.WriteLine(JsonSerializer.Serialize(new { valid = true, observations = 80,
                    distinctLemmas = plan.Observations.Select(o => o.CanonicalInfinitive).Distinct().Count(),
                    originalQueries = plan.Observations.Select(o => (o.VerbId, o.QueryType)).Distinct().Count(),
                    providerCalls = 0, databaseConnections = 0 }, BenchmarkProtocol.Json)); return 0;
            }
            if (args.Length != 4) throw new BenchmarkException("translation_approval_and_output_required");
            using var cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler stop = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
            Console.CancelKeyPress += stop;
            try
            {
                if (args[0] == "translation-only-calibrate")
                {
                    var approval = await ReadTranslation<ReadOnlyCalibrationApproval>(args[2]);
                    approval.Validate(DateTime.UtcNow);
                    Env.Load(Path.Combine(root, "backend", ".env"));
                    var connection = Environment.GetEnvironmentVariable("DATABASE_CONNECTION_STRING")
                        ?? throw new BenchmarkException("database_connection_not_configured");
                    var excluded = reference.RootElement.GetProperty("verbs").EnumerateArray().SelectMany(v =>
                        new[] { v.GetProperty("canonicalLemma").GetString()!, v.GetProperty("citationForm").GetString()! }
                            .Concat(v.GetProperty("acceptableOwnerLemmas").EnumerateArray().Select(x => x.GetString()!))).Distinct().ToArray();
                    var result = await TranslationOnlyCalibration.RunAsync(connection, approval, excluded, new(args[3]), cancellation.Token);
                    Console.WriteLine(JsonSerializer.Serialize(new { result.Valid, result.SelectedLemma, result.InflectedQuery,
                        result.FixedDatabaseMs, result.Combined }, BenchmarkProtocol.Json)); return result.Valid ? 0 : 3;
                }
                if (args[0] != "translation-only-run") throw new BenchmarkException("unsupported_translation_command");
                var paid = await ReadTranslation<TranslationOnlyApproval>(args[2]); paid.Validate(DateTime.UtcNow);
                if (paid.PlanId != plan.Id) throw new BenchmarkException("translation_approval_plan_mismatch");
                var calibration = await ReadTranslation<TranslationCalibration>(Path.Combine(directory, "database-retrieval-calibration.json"));
                if (!calibration.Valid || calibration.FixedDatabaseMs is not > 0)
                    throw new BenchmarkException("frozen_database_calibration_required");
                await VerifyTranslationFreezeAsync(root, directory);
                var output = Path.GetFullPath(args[3]);
                if (Directory.Exists(output)) throw new BenchmarkException("new_translation_output_required");
                Env.Load(Path.Combine(root, "backend", ".env"));
                var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
                if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Any(char.IsWhiteSpace))
                    throw new BenchmarkException("provider_not_configured_before_dispatch");
                // The shared lease directory prevents an approval being consumed in a different research runner.
                var leases = Path.Combine(Path.GetTempPath(), "lexiloop-comparative-approvals"); Directory.CreateDirectory(leases);
                using (var lease = new FileStream(Path.Combine(leases, paid.Id.ToString("N") + ".json"), FileMode.CreateNew,
                    FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
                { JsonSerializer.Serialize(lease, paid, BenchmarkProtocol.Json); lease.Flush(true); }
                Directory.CreateDirectory(output);
                using var ledger = new BenchmarkLedger(paid.MaximumUsd, paid.ExpiresAtUtc, Path.Combine(output, "budget.jsonl"));
                using var handler = new BenchmarkRateHandler(new HttpClientHandler { AllowAutoRedirect = false });
                using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var store = new TranslationOnlyStore(output);
                await store.SaveAsync("authorization.json", paid);
                var producer = new TranslationOnlyClient(http, () => key, profiles.Producer, ledger, store);
                var samples = await TranslationOnlyRunner.RunAsync(plan, calibration, producer, ledger, store, cancellation.Token, "live");
                Console.WriteLine(JsonSerializer.Serialize(new { recorded = samples.Count(s => s.Status != "unstarted"),
                    unstarted = samples.Count(s => s.Status == "unstarted"), knownUsd = producer.Attempts.Sum(a => a.ActualUsd ?? 0),
                    unknownReservedUsd = producer.Attempts.Where(a => a.State == "unknown").Sum(a => a.ReservedUsd) }, BenchmarkProtocol.Json));
                return samples.All(s => s.Status == "available") ? 0 : 3;
            }
            finally { Console.CancelKeyPress -= stop; }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Translation-only operation stopped safely: " + (e is BenchmarkException b ? b.Code : e.GetType().Name));
            return 2;
        }
    }

    private static async Task<T> ReadTranslation<T>(string file) => JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(file), BenchmarkProtocol.Json)
        ?? throw new BenchmarkException("translation_input_missing");

    private static async Task VerifyTranslationFreezeAsync(string root, string directory)
    {
        using var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "source-freeze.json")));
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "plan.json", "profiles.json", "producer-prompt.txt", "paired-verifier-prompt.txt",
            "paired-verifier-contract.json", "database-retrieval-calibration.json", "evaluation-rubric.json"
        };
        foreach (var file in snapshot.RootElement.GetProperty("files").EnumerateArray())
        {
            var name = file.GetProperty("path").GetString()!;
            if (Path.IsPathRooted(name) || name.Split('/').Any(p => p is ".." or "." or "") || name.Contains('\\'))
                throw new BenchmarkException("invalid_freeze_path");
            var current = await File.ReadAllBytesAsync(Path.Combine(root, name));
            if (!current.AsSpan().SequenceEqual(Convert.FromBase64String(file.GetProperty("contentBase64").GetString()!)))
                throw new BenchmarkException("translation_source_freeze_mismatch");
            if (Path.GetDirectoryName(Path.GetFullPath(Path.Combine(root, name))) == directory) required.Remove(Path.GetFileName(name));
        }
        if (required.Count != 0) throw new BenchmarkException("incomplete_translation_source_freeze");
    }
}
