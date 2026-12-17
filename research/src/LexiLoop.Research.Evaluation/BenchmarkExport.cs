using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LexiLoop.Research.Evaluation;

public static class BenchmarkExport
{
    public static async Task WriteAsync(BenchmarkRun run, string directory, CancellationToken token = default)
    {
        var output = Path.GetFullPath(directory);
        Directory.CreateDirectory(output);
        var destination = Path.Combine(output, run.RunId.ToString("N"));
        if (Directory.Exists(destination)) throw new BenchmarkException("export_already_exists");
        Directory.CreateDirectory(destination);
        // CreateNew is the ownership guard: never overwrite another run or resume a partial export.
        await using var manifest = new FileStream(Path.Combine(destination, "run.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(manifest, run, BenchmarkProtocol.Json, token);
        await manifest.FlushAsync(token);
        await NewFile("samples.csv", SamplesCsv(run));
        await NewFile("calls.csv", CallsCsv(run));
        await NewFile("summary.csv", SummaryCsv(run));
        await NewFile("quality.csv", QualityCsv(run));
        async Task NewFile(string name, string text)
        {
            await using var stream = new FileStream(Path.Combine(destination, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(text.AsMemory(), token);
        }
    }

    public static string SamplesCsv(BenchmarkRun run)
    {
        var lines = new List<string> { Row("run_id", "mode", "reference_status", "arm", "scenario", "repetition", "case_id", "query",
            "query_language", "occurrence", "status", "latency_ms", "first_usable_ms", "cache_hit", "precision", "coverage", "failure", "exact_match", "unscored_facts") };
        foreach (var t in run.Trials)
            foreach (var s in t.Samples)
                lines.Add(Row(run.RunId, run.Mode, run.ReferenceStatus, t.Arm, t.Scenario, t.Repetition, t.CaseId, t.Query,
                    t.QueryLanguage, s.Occurrence, s.Status, s.LatencyMs, s.FirstUsableMs, s.CacheHit,
                    s.Quality?.Precision, s.Quality?.Coverage, s.Failure ?? t.Failure, s.Quality?.ExactMatch, s.Quality?.Unscored));
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string CallsCsv(BenchmarkRun run)
    {
        var lines = new List<string> { Row("run_id", "trial_order", "arm", "scenario", "case_id", "call_id", "kind", "model", "state",
            "duration_ms", "input_tokens", "output_tokens", "reasoning_tokens", "reserved_usd", "actual_usd", "counted_input_tokens", "stage", "schema", "role", "job_id", "count_call_id", "cached_input_tokens", "cache_write_30m_tokens", "uncached_input_tokens", "provider_http_status", "provider_error_code", "provider_error_type") };
        foreach (var t in run.Trials)
            foreach (var c in t.Calls)
                lines.Add(Row(run.RunId, t.Order, t.Arm, t.Scenario, t.CaseId, c.Id, c.Kind, c.Model, c.State,
                    c.DurationMs, c.InputTokens, c.OutputTokens, c.ReasoningTokens, c.ReservedUsd, c.ActualUsd, c.CountedInputTokens,
                    c.Stage, c.Schema, c.Role, c.JobId, c.CountCallId, c.CacheUsage?.CachedInputTokens, c.CacheUsage?.CacheWrite30mTokens,
                    c.CacheUsage is null || c.InputTokens is null ? null : c.InputTokens - c.CacheUsage.CachedInputTokens - c.CacheUsage.CacheWrite30mTokens,
                    c.HttpFailure?.Status, c.HttpFailure?.ErrorCode, c.HttpFailure?.ErrorType));
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string SummaryCsv(BenchmarkRun run)
    {
        var lines = new List<string> { Row("arm", "scenario", "requests", "successful", "failed", "cancelled", "mean_ms", "p50_ms", "p95_ms",
            "physical_calls", "count_calls", "generation_calls", "unknown_calls", "input_tokens", "output_tokens", "reasoning_tokens",
            "actual_usd", "unknown_reserved_usd", "precision", "coverage", "cache_hit_rate") };
        lines.AddRange(run.Aggregates.Select(a => Row(a.Arm, a.Scenario, a.Requests, a.Successful, a.Failed, a.Cancelled,
            a.MeanMs, a.P50Ms, a.P95Ms, a.PhysicalCalls, a.CountCalls, a.GenerationCalls, a.UnknownCalls,
            a.InputTokens, a.OutputTokens, a.ReasoningTokens, a.ActualUsd, a.UnknownReservedUsd, a.Precision, a.Coverage, a.CacheHitRate)));
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string QualityCsv(BenchmarkRun run)
    {
        var lines = new List<string> { Row("trial_order", "arm", "scenario", "case_id", "occurrence", "category", "correct", "incorrect", "required", "covered", "missing", "precision", "coverage") };
        foreach (var t in run.Trials) foreach (var s in t.Samples)
            if (s.Quality is not null) foreach (var c in s.Quality.Categories)
                lines.Add(Row(t.Order, t.Arm, t.Scenario, t.CaseId, s.Occurrence, c.Key, c.Value.Correct, c.Value.Incorrect, c.Value.Required, c.Value.Covered, c.Value.Missing, c.Value.Precision, c.Value.Coverage));
        return string.Join("\r\n", lines) + "\r\n";
    }

    private static string Row(params object?[] values) => string.Join(',', values.Select(value =>
    {
        var text = value switch { null => "", IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => value.ToString()! };
        if (text.TrimStart().StartsWith('=') || text.TrimStart().StartsWith('+')
            || text.TrimStart().StartsWith('-') || text.TrimStart().StartsWith('@')) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }));
}
