using System.Diagnostics;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.PairedTranslationVerification;

public sealed class DispatchContext(Guid id, string observationId, string kind)
{
    public Guid Id { get; } = id;
    public string ObservationId { get; } = observationId;
    public string Kind { get; } = kind;
    public Stopwatch Waiting { get; } = Stopwatch.StartNew();
    public bool Attempted { get; set; }
}
public sealed class PairedAdmissionHandler(HttpMessageHandler inner, BenchmarkLedger ledger, TranslationOnlyStore store) : DelegatingHandler(inner)
{
    public static readonly HttpRequestOptionsKey<DispatchContext> ContextKey = new("test04b-local-context");
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var context = request.Options.TryGetValue(ContextKey, out var value) ? value : throw new BenchmarkException("dispatch_context_missing");
        token.ThrowIfCancellationRequested(); ledger.EnsureOpen();
        var admittedAtUtc = DateTime.UtcNow; var admissionMs = context.Waiting.Elapsed.TotalMilliseconds;
        await store.SaveAsync(context.Id.ToString("N") + ".admitted.json", new { context.Id, context.ObservationId, context.Kind, admittedAtUtc, admissionMs, boundary = "inner_handler_after_existing_rate_limiter;not_wire_or_model_inference" });
        token.ThrowIfCancellationRequested(); ledger.EnsureOpen(); context.Attempted = true;
        var watch = Stopwatch.StartNew();
        try { return await base.SendAsync(request, token); }
        finally { await store.SaveAsync(context.Id.ToString("N") + ".transport-timing.json", new { context.Id, context.ObservationId, context.Kind, postAdmissionHeadersMs = watch.Elapsed.TotalMilliseconds, boundary = "inner_handler_until_headers_or_exception;excludes_outer_body_buffering;not_isolated_model_time" }); }
    }
}
