using System.Text.Json;
using DotNetEnv;
using LexiLoop.Research.Evaluation;
using LexiLoop.Research.PairedTranslationVerification;

return await PairedProgram.ExecuteAsync(args);

namespace LexiLoop.Research.PairedTranslationVerification
{
public static class PairedProgram
{
    public static async Task<int> ExecuteAsync(string[] args)
    {
        try
        {
            if (args.Length < 2 || args[0] is not ("paired-validate" or "paired-run")) throw new BenchmarkException("paired_arguments_required");
            var directory = Path.GetFullPath(args[1]); var root = new DirectoryInfo(directory).Parent?.Parent?.Parent?.Parent?.FullName ?? throw new BenchmarkException("paired_directory_required");
            if (!File.Exists(Path.Combine(root, "AGENTS.md")) || Path.GetRelativePath(root, directory).Replace('\\', '/') != "research/experiments/german-verbs-translation-only-v1/with-verifier") throw new BenchmarkException("paired_directory_required");
            var source = Path.Combine(root, "research/experiments/german-verbs-translation-only-v1/without-verifier");
            var selection = await Read<PairedSelection>(Path.Combine(directory, "paired-selection.json"));
            using var contract = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "paired-verifier-contract.json")));
            var profile = contract.RootElement.GetProperty("profile").Deserialize<BenchmarkModelProfile>(BenchmarkProtocol.Json)!; profile.Validate();
            var prompt = await File.ReadAllTextAsync(Path.Combine(directory, "verifier-prompt.txt"));
            await ValidateInputs(root, directory, source, selection, profile, prompt, contract.RootElement);
            if (args[0] == "paired-validate") { Console.WriteLine(JsonSerializer.Serialize(new { valid = true, observations = 80, candidates = selection.Observations.Sum(o => o.Candidates.Count), fixedDatabaseMs = selection.FixedDatabaseMs, providerOperations = 0, databaseConnections = 0 }, BenchmarkProtocol.Json)); return 0; }
            if (args.Length != 4) throw new BenchmarkException("fresh_paired_approval_and_output_required");
            await VerifyFreeze(root, Path.Combine(directory, "source-inputs-freeze.json"), requiredPaths: new[] { "research/tools/LexiLoop.PairedTranslationVerification/Program.cs", "research/tools/LexiLoop.PairedTranslationVerification/PairedClient.cs", "research/experiments/german-verbs-translation-only-v1/with-verifier/paired-selection.json", "research/experiments/german-verbs-translation-only-v1/with-verifier/analysis-policy.json", "research/experiments/german-verbs-translation-only-v1/with-verifier/paired-verifier-contract.json", "research/experiments/german-verbs-translation-only-v1/without-verifier/linguistic-judgments.freeze.json" });
            var approval = await Read<PairedApproval>(args[2]); approval.Validate(DateTime.UtcNow);
            var output = Path.GetFullPath(args[3]); if (Directory.Exists(output)) throw new BenchmarkException("new_paired_output_required");
            Env.Load(Path.Combine(root, "backend", ".env")); var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Any(char.IsWhiteSpace)) throw new BenchmarkException("provider_not_configured_before_dispatch");
            var leases = Path.Combine(Path.GetTempPath(), "lexiloop-comparative-approvals"); Directory.CreateDirectory(leases);
            using (var lease = new FileStream(Path.Combine(leases, approval.Id.ToString("N") + ".json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough)) { JsonSerializer.Serialize(lease, approval, BenchmarkProtocol.Json); lease.Flush(true); }
            Directory.CreateDirectory(output); var store = new TranslationOnlyStore(output);
            using var ledger = new BenchmarkLedger(approval.MaximumUsd, approval.ExpiresAtUtc, Path.Combine(output, "budget.jsonl"));
            using var handler = new BenchmarkRateHandler(new PairedAdmissionHandler(new HttpClientHandler { AllowAutoRedirect = false }, ledger, store));
            using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            await store.SaveAsync("authorization.json", approval); using var cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler stop = (_, e) => { e.Cancel = true; cancellation.Cancel(); }; Console.CancelKeyPress += stop;
            try
            {
                var client = new PairedClient(http, () => key, profile, ledger, store, prompt, contract.RootElement.GetProperty("responseSchema"));
                var rows = await PairedRunner.RunAsync(selection, client, ledger, store, cancellation.Token, "live");
                Console.WriteLine(JsonSerializer.Serialize(new { recorded = rows.Count(s => s.Status != "unstarted"), available = rows.Count(s => s.Status == "available"), verifiedEmpty = rows.Count(s => s.Status == "verified_empty"), failed = rows.Count(s => s.Status == "failed"), unstarted = rows.Count(s => s.Status == "unstarted"), knownUsd = client.Attempts.Sum(a => a.ActualUsd ?? 0), unknownReservedUsd = client.Attempts.Where(a => a.State == "unknown").Sum(a => a.ReservedUsd) }, BenchmarkProtocol.Json));
                return rows.All(s => s.Status is "available" or "verified_empty") ? 0 : 3;
            } finally { Console.CancelKeyPress -= stop; }
        }
        catch (Exception e) { Console.Error.WriteLine("Paired operation stopped safely: " + (e is BenchmarkException b ? b.Code : e.GetType().Name)); return 2; }
    }
    public static async Task ValidateInputs(string root, string directory, string source, PairedSelection selection, BenchmarkModelProfile profile, string prompt, JsonElement contract)
    {
        if (selection.Version != "test04b-paired-selection-v1" || selection.Id != "test04b-paired-verifier" || selection.FixedDatabaseMs != 14.36975 || selection.Observations.Count != 80 || selection.Observations.Sum(o => o.Candidates.Count) != 798) throw new BenchmarkException("paired_selection_drift");
        foreach (var (local, previous) in new[] { ("paired-verifier-contract.json", "paired-verifier-contract.json"), ("profiles.json", "profiles.json"), ("verifier-prompt.txt", "paired-verifier-prompt.txt") })
            if (!File.ReadAllBytes(Path.Combine(directory, local)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source, previous)))) throw new BenchmarkException("frozen_verifier_contract_drift");
        if (profile.SendPromptCacheOptions || prompt != contract.GetProperty("prompt").GetString()) throw new BenchmarkException("frozen_verifier_prompt_drift");
        using var historical = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "research/experiments/german-verbs-unseen-evaluation-v1/profiles.json")));
        var previousProfile = historical.RootElement.GetProperty("verification");
        if (profile.Model != previousProfile.GetProperty("model").GetString() || profile.ReasoningEffort != previousProfile.GetProperty("reasoningEffort").GetString() || profile.MaxOutputTokens != previousProfile.GetProperty("maxOutputTokens").GetInt32() || profile.TimeoutSeconds != previousProfile.GetProperty("timeoutSeconds").GetInt32()) throw new BenchmarkException("test03_verifier_profile_drift");
        using var calibration = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(source, "database-retrieval-calibration.json")));
        if (!calibration.RootElement.GetProperty("valid").GetBoolean() || calibration.RootElement.GetProperty("fixedDatabaseMs").GetDouble() != 14.36975) throw new BenchmarkException("calibration_drift");
        if (selection.InputRunRelativePath != "research/experiments/german-verbs-translation-only-v1/without-verifier/observations/f4429e95-3eb5-4ca5-9734-306a94cd6810/run.json") throw new BenchmarkException("original_run_required");
        using var originalRun = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, selection.InputRunRelativePath)));
        var originals = originalRun.RootElement.GetProperty("samples").EnumerateArray().ToArray(); if (originals.Length != 80 || originalRun.RootElement.GetProperty("mode").GetString() != "live") throw new BenchmarkException("original_observations_required");
        for (var i = 0; i < originals.Length; i++)
        {
            var s = originals[i]; var o = selection.Observations[i]; var identity = s.GetProperty("identity").Deserialize<TranslationOnlyIdentity>(BenchmarkProtocol.Json)!;
            var parsed = TranslationList.Parse(identity.Id, s.GetProperty("output").GetProperty("originalPayload").GetString()!);
            var candidates = parsed.Candidates.Select(c => new PairedCandidate(c.Id, c.OriginalText!)).ToArray();
            var attempts = s.GetProperty("attempts").EnumerateArray().Where(a => a.GetProperty("kind").GetString() == "generation").ToArray();
            if (s.GetProperty("status").GetString() != "available" || !s.GetProperty("output").GetProperty("structuralValid").GetBoolean() || !parsed.StructuralValid || identity != o.Identity || !candidates.SequenceEqual(o.Candidates) || o.GenerationStageMs != s.GetProperty("generationStageMs").GetDouble()
                || o.GenerationKnownUsd != attempts.Sum(a => a.GetProperty("actualUsd").GetDecimal()) || o.GenerationInputTokens != attempts.Sum(a => a.GetProperty("inputTokens").GetInt32()) || o.GenerationOutputTokens != attempts.Sum(a => a.GetProperty("outputTokens").GetInt32())) throw new BenchmarkException("original_candidate_or_receipt_drift");
        }
        await VerifyFreeze(root, Path.Combine(source, "source-freeze.json"), expectedCount: 528);
    }
    private static async Task<T> Read<T>(string file) => JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(file), BenchmarkProtocol.Json) ?? throw new BenchmarkException("paired_input_missing");
    public static async Task VerifyFreeze(string root, string file, int? expectedCount = null, IReadOnlyList<string>? requiredPaths = null)
    {
        using var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        var entries = snapshot.RootElement.GetProperty("files").EnumerateArray().ToArray();
        if (entries.Length == 0 || (expectedCount.HasValue && entries.Length != expectedCount.Value)) throw new BenchmarkException("incomplete_paired_freeze");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var path = entry.GetProperty("path").GetString()!; if (Path.IsPathRooted(path) || path.Contains('\\') || path.Split('/').Any(p => p is ".." or "." or "")) throw new BenchmarkException("invalid_paired_freeze_path");
            if (!paths.Add(path)) throw new BenchmarkException("duplicate_paired_freeze_path");
            if (!(await File.ReadAllBytesAsync(Path.Combine(root, path))).AsSpan().SequenceEqual(Convert.FromBase64String(entry.GetProperty("contentBase64").GetString()!))) throw new BenchmarkException("paired_source_freeze_mismatch");
        }
        if (requiredPaths is not null && requiredPaths.Any(p => !paths.Contains(p))) throw new BenchmarkException("incomplete_paired_freeze");
    }
}
}
