using System.Diagnostics;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.PairedTranslationVerification;

public static class PairedRunner
{
    public static async Task<IReadOnlyList<PairedSample>> RunAsync(PairedSelection selection, PairedClient verifier, BenchmarkLedger ledger, TranslationOnlyStore store, CancellationToken token, string mode = "synthetic")
    {
        if (mode is not ("live" or "synthetic") || selection.FixedDatabaseMs != 14.36975 || selection.Observations.Count != 80) throw new BenchmarkException("invalid_paired_run");
        await store.SaveAsync("run-header.json", new { version = "test04b-paired-observations-v1", mode, selection, startedAtUtc = DateTime.UtcNow, newTranslationOperations = 0, mappingOperations = 0, databaseConnections = 0, timer = "preparation,counting,rate admission,verification,parse,binding validation,filtering;raw/checkpoint archival excluded;budget journal included" });
        var rows = new List<PairedSample>(); string? stopped = null;
        foreach (var original in selection.Observations)
        {
            if (stopped is null) try { token.ThrowIfCancellationRequested(); ledger.EnsureOpen(); } catch { stopped = "allocation_or_cancellation_before_start"; }
            var baseline = selection.FixedDatabaseMs + original.GenerationStageMs;
            if (stopped is not null) { rows.Add(new(original, "unstarted", null, null, selection.FixedDatabaseMs, baseline, null, null, [], [], stopped)); continue; }
            await store.SaveAsync(original.Identity.Id + ".initialized.json", new { original, atUtc = DateTime.UtcNow, selection.FixedDatabaseMs });
            var archiveBefore = store.ArchivalMs; var watch = Stopwatch.StartNew(); DecisionOutput? output = null; string? failure = null; IReadOnlyList<PairedCandidate> retained = []; var filteringMs = 0d;
            try
            {
                output = await verifier.VerifyAsync(original, token); failure = output.Failure;
                var filtering = Stopwatch.StartNew(); retained = output.Retained(original.Candidates); filteringMs = filtering.Elapsed.TotalMilliseconds;
            }
            catch (Exception e) { failure = e is BenchmarkException b ? b.Code : e is OperationCanceledException ? "cancelled_or_timed_out" : e.GetType().Name; }
            watch.Stop(); output ??= verifier.LastOutput; if (failure is not null) retained = [];
            var elapsed = Math.Max(0, watch.Elapsed.TotalMilliseconds - (store.ArchivalMs - archiveBefore));
            var attempts = verifier.Attempts.Where(a => a.ObservationId == original.Identity.Id).ToArray();
            if (attempts.Any(a => a.State == "unknown")) stopped = "unknown_billing_no_retry";
            try { ledger.EnsureOpen(); } catch { stopped ??= "allocation_stopped_no_retry"; }
            var sample = new PairedSample(original, failure is not null ? "failed" : retained.Count == 0 ? "verified_empty" : "available", elapsed, verifier.BindingValidationMs + filteringMs, selection.FixedDatabaseMs, baseline, baseline + elapsed, output, retained, attempts, failure);
            rows.Add(sample); await store.SaveAsync(original.Identity.Id + ".completed.json", sample);
        }
        await store.SaveAsync("run.json", new { version = "test04b-paired-run-v1", mode, finishedAtUtc = DateTime.UtcNow, planned = 80, initialized = rows.Count(s => s.Status != "unstarted"), unstarted = rows.Count(s => s.Status == "unstarted"), samples = rows, attempts = verifier.Attempts, stopped, databaseConnections = 0, newTranslationOperations = 0, mappingOperations = 0, canonicalPersistence = "not_applicable" });
        return rows;
    }
}
