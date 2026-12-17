using System.Diagnostics;

namespace LexiLoop.Research.Evaluation;

public static class TranslationOnlyRunner
{
    public static async Task<IReadOnlyList<TranslationOnlySample>> RunAsync(TranslationOnlyPlan plan,
        TranslationCalibration calibration, TranslationOnlyClient producer, BenchmarkLedger ledger,
        TranslationOnlyStore store, CancellationToken token, string mode = "synthetic")
    {
        if (mode is not ("live" or "synthetic")) throw new BenchmarkException("invalid_translation_mode");
        if (!calibration.Valid || calibration.FixedDatabaseMs is not > 0)
            throw new BenchmarkException("frozen_database_calibration_required");
        await store.SaveAsync("run-header.json", new { version = "lexiloop-test04a-observations-v1", mode, plan,
            startedAtUtc = DateTime.UtcNow, databaseRetrievalMs = calibration.FixedDatabaseMs,
            calibration.FrozenAtUtc, canonicalResolution = "simulated_frozen_query_mapping", verifierOperations = 0,
            timer = "request preparation,counting,rate admission,generation,parsing and validation;raw/checkpoint archival excluded;budget journal IO included" });
        var rows = new List<TranslationOnlySample>(); string? stopped = null;
        foreach (var identity in plan.Observations)
        {
            if (stopped is null)
            {
                try { token.ThrowIfCancellationRequested(); ledger.EnsureOpen(); }
                catch (Exception e) { stopped = e is OperationCanceledException ? "cancelled_before_start" : "allocation_stopped_before_start"; }
            }
            if (stopped is not null)
            {
                rows.Add(new(identity, "unstarted", null, null, calibration.FixedDatabaseMs.Value, null, null, [], stopped));
                continue;
            }
            await store.SaveAsync(identity.Id + ".initialized.json", new { identity, atUtc = DateTime.UtcNow,
                databaseRetrievalMs = calibration.FixedDatabaseMs, canonicalResolution = "simulated_not_queried" });
            var archiveBefore = store.ArchivalMs; var watch = Stopwatch.StartNew();
            TranslationList? output = null; string? failure = null;
            try
            {
                output = await producer.GenerateAsync(identity, token);
                failure = output.Failure;
            }
            catch (Exception e)
            {
                failure = e is BenchmarkException b ? b.Code : e is OperationCanceledException ? "cancelled_or_timed_out" : e.GetType().Name;
                if (failure is "benchmark_cost_limit" or "benchmark_allocation_stopped") stopped = failure;
            }
            watch.Stop();
            var elapsed = Math.Max(0, watch.Elapsed.TotalMilliseconds - (store.ArchivalMs - archiveBefore));
            var attempts = producer.Attempts.Where(a => a.ObservationId == identity.Id).ToArray();
            if (attempts.Any(a => a.State == "unknown")) stopped = "unknown_billing_no_retry";
            try { ledger.EnsureOpen(); } catch (BenchmarkException) { stopped ??= "allocation_stopped_no_retry"; }
            var sample = new TranslationOnlySample(identity, failure is null ? "available" : "failed", elapsed,
                producer.StructuralValidationMs, calibration.FixedDatabaseMs.Value, calibration.FixedDatabaseMs + elapsed,
                output ?? producer.LastOutput, attempts, failure);
            rows.Add(sample); await store.SaveAsync(identity.Id + ".completed.json", sample);
        }
        await store.SaveAsync("run.json", new { version = "lexiloop-test04a-run-v1", mode, finishedAtUtc = DateTime.UtcNow,
            planned = 80, initialized = rows.Count(r => r.Status != "unstarted"), unstarted = rows.Count(r => r.Status == "unstarted"),
            samples = rows, attempts = producer.Attempts, stopped, databaseForExperimentalVerbsAccessed = false,
            canonicalPersistence = "not_applicable", grammarPreservationForExperimentalVerbs = "not_applicable" });
        return rows;
    }
}
