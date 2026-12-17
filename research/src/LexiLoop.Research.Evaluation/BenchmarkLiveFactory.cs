using System.Diagnostics;
using System.Text.Json;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Research.Evaluation;

public sealed class BenchmarkLiveFactory : IBenchmarkTrialFactory
{
    private readonly BenchmarkApproval approval;
    private readonly BenchmarkLedger ledger;
    private readonly BenchmarkRateHandler handler;
    private readonly bool synthetic;
    private readonly Func<string?> key;
    private readonly string journals;
    private bool activeTrial;
    private readonly BenchmarkEvidenceArchive? evidence;
    public BenchmarkLiveFactory(BenchmarkApproval approval, Func<string?> keyAccessor, string journalDirectory, BenchmarkEvidenceArchive? evidence = null)
        : this(approval, keyAccessor, journalDirectory, null, evidence) { }

    public static BenchmarkLiveFactory CreateSynthetic(BenchmarkPlan plan, BenchmarkModelProfile mapping,
        BenchmarkModelProfile content, HttpMessageHandler fakeTransport, string journalDirectory, BenchmarkDatabaseTarget? target = null, BenchmarkOptimizationProfile? optimization = null)
    {
        ArgumentNullException.ThrowIfNull(fakeTransport);
        if (fakeTransport is HttpClientHandler or SocketsHttpHandler) throw new BenchmarkException("fake_transport_required");
        return new(new BenchmarkApproval(Guid.NewGuid(), plan, mapping, content, content, 10, DateTime.UtcNow.AddHours(1), false, true)
            { Target = target ?? BenchmarkDatabaseTarget.Legacy, Optimization = optimization },
            () => "synthetic-test-credential", journalDirectory, fakeTransport);
    }

    private BenchmarkLiveFactory(BenchmarkApproval approval, Func<string?> keyAccessor, string journalDirectory,
        HttpMessageHandler? fakeTransport, BenchmarkEvidenceArchive? evidence = null)
    {
        synthetic = fakeTransport is not null;
        if (!synthetic) approval.Validate(DateTime.UtcNow);
        else { BenchmarkValidation.Plan(approval.Plan); approval.Mapping.Validate(); approval.Content.Validate(); approval.Direct.Validate(); approval.Target.Validate(); approval.Optimization?.Validate(approval.Plan, approval.Mapping, approval.Content); }
        this.evidence = evidence;
        var transport = fakeTransport ?? new HttpClientHandler { AllowAutoRedirect = false };
        handler = new(evidence?.Wrap(transport) ?? transport);
        this.approval = approval; key = keyAccessor;
        journals = Path.GetFullPath(journalDirectory); Directory.CreateDirectory(journals);
        // A machine-wide one-shot lease cannot be bypassed by choosing another output folder.
        var leases = Path.Combine(Path.GetTempPath(), "lexiloop-comparative-approvals"); Directory.CreateDirectory(leases);
        if (!synthetic) using (var lease = new FileStream(Path.Combine(leases, approval.Id.ToString("N") + ".json"), FileMode.CreateNew))
        { JsonSerializer.Serialize(lease, approval, BenchmarkProtocol.Json); lease.Flush(true); }
        ledger = new(approval.MaximumUsd, approval.ExpiresAtUtc, Path.Combine(journals, "budget.jsonl"));
    }
    public string Mode => synthetic ? "synthetic_postgres" : "live";
    public IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string>
    {
        ["mappingProfile"] = JsonSerializer.Serialize(approval.Mapping, BenchmarkProtocol.Json),
        ["contentProfile"] = JsonSerializer.Serialize(approval.Content, BenchmarkProtocol.Json),
        ["directProfile"] = JsonSerializer.Serialize(approval.Direct, BenchmarkProtocol.Json),
        ["optimization"] = JsonSerializer.Serialize(approval.Optimization, BenchmarkProtocol.Json),
        ["directInstructions"] = BenchmarkDirectClient.Instructions,
        ["directSchema"] = BenchmarkDirectClient.Schema().ToJsonString(),
        ["runtime"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        ["target"] = JsonSerializer.Serialize(approval.Target, BenchmarkProtocol.Json),
        ["rate"] = "20 physical requests/minute; 2 in-flight; all arms",
        ["hybridMonetaryPolicy"] = "Finite run-wide allocation; uncapped Development per-owner/query policy; token and rate limits preserved",
        ["wireEvidenceVersion"] = evidence is null ? "disabled" : BenchmarkEvidenceArchive.Version,
        ["databaseRetention"] = "Created databases retained for inspection; no existing data reset",
        ["approvalId"] = approval.Id.ToString(), ["maximumUsd"] = approval.MaximumUsd.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };
    public async Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string trialId, CancellationToken token)
    {
        if (activeTrial || !approval.Plan.Arms.Contains(arm)) throw new BenchmarkException("invalid_trial_lifecycle");
        if (!approval.Plan.Snapshots.Any(s => JsonSerializer.Serialize(s, BenchmarkProtocol.Json)
            == JsonSerializer.Serialize(snapshot, BenchmarkProtocol.Json))) throw new BenchmarkException("snapshot_not_approved");
        if (DateTime.UtcNow >= approval.ExpiresAtUtc) throw new BenchmarkException("approval_expired");
        if (arm != "db_only") ledger.EnsureOpen();
        var (target, state) = await BenchmarkDatabase.CreateAsync(snapshot, trialId, token, approval.Target);
        OpenAiDictionaryRunBudget? budget = null; ServiceProvider? services = null;
        try
        {
            var values = new Dictionary<string, string?> { ["ConnectionStrings:LexiLoopDb"] = target.ConnectionString };
            approval.Mapping.AddConfiguration(values, "MAPPING"); approval.Content.AddConfiguration(values, "CONTENT");
            approval.Optimization?.Verification.AddConfiguration(values, "VERIFICATION");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            var collection = new ServiceCollection();
            collection.AddLogging(l => l.ClearProviders());
            if (arm == "hybrid")
            {
                budget = new(ledger.Remaining, Guid.NewGuid(), Path.Combine(journals, "hybrid-" + trialId + ".jsonl"), approval.ExpiresAtUtc);
                collection.AddSingleton(budget);
                collection.AddSingleton<IDictionaryQueryAllocation>(new OpenAiDictionaryQueryAllocation(budget, true));
                collection.AddSingleton(new OpenAiDictionaryTransport(new HttpClient(handler, false)
                    { Timeout = Timeout.InfiniteTimeSpan }, key));
                collection.AddSingleton(approval.Optimization is { } experiment
                    ? OpenAiDictionaryModels.ForResearch(configuration, experiment.StandardOutput, experiment.PromptCaching)
                    : OpenAiDictionaryModels.FromConfiguration(configuration));
            }
            collection.AddInfrastructure(configuration, Directory.GetCurrentDirectory());
            collection.Replace(ServiceDescriptor.Scoped<ICurrentUserService, FakeCurrentUserService>());
            // The approved outer allocation bounds the research run. Legacy per-owner USD
            // ceilings cannot represent the current configurable content-model reservation.
            collection.Replace(ServiceDescriptor.Singleton(new DictionaryQueryRuntimePolicy(arm == "hybrid", EnforceCostLimits: false)));
            if (arm == "hybrid") collection.Replace(ServiceDescriptor.Scoped(p => new OpenAiDictionaryProvider(
                p.GetRequiredService<OpenAiDictionaryTransport>(), p.GetRequiredService<OpenAiDictionaryCallLimiter>(),
                p.GetServices<IDictionaryAiWorkAuthorizer>(), enabled: true,
                runBudget: p.GetRequiredService<OpenAiDictionaryRunBudget>(), models: p.GetRequiredService<OpenAiDictionaryModels>())));
            services = collection.BuildServiceProvider();
            if (arm == "hybrid")
            {
                await using var scope = services.CreateAsyncScope();
                var gate = services.GetRequiredService<DictionaryQueryDispatchGate>();
                await gate.InitializeAsync(scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
                    services.GetRequiredService<IDictionaryQueryAllocation>(), services.GetRequiredService<OpenAiDictionaryCallLimiter>(), token);
                while (!gate.Ready) { ledger.EnsureOpen(); await Task.Delay(100, token); }
            }
            var directHttp = arm == "direct_llm" ? new HttpClient(handler, false) { Timeout = Timeout.InfiniteTimeSpan } : null;
            var trial = new LiveTrial(arm, target, state, services, budget, ledger,
                directHttp is null ? null : new(directHttp, key, approval.Direct, ledger), directHttp,
                () => activeTrial = false, test =>
                {
                    if (!synthetic && !approval.Plan.Cases.Any(c => c.Id == test.Id && c.Query == test.Query
                        && c.QueryLanguage == test.QueryLanguage && c.SnapshotId == snapshot.Id))
                        throw new BenchmarkException("case_not_approved");
                });
            evidence?.BeginTrial(arm, snapshot.Id, trialId);
            activeTrial = true; trial.Start(); return trial;
        }
        catch
        {
            if (services is not null) await services.DisposeAsync(); budget?.Dispose(); throw;
        }
    }
    public ValueTask DisposeAsync() { handler.Dispose(); ledger.Dispose(); return ValueTask.CompletedTask; }

    private sealed class LiveTrial(string arm, BenchmarkDatabaseInstance target, BenchmarkState state,
        ServiceProvider services, OpenAiDictionaryRunBudget? budget, BenchmarkLedger ledger,
        BenchmarkDirectClient? direct, HttpClient? directHttp, Action closed, Action<BenchmarkCase> validateCase) : IBenchmarkTrial
    {
        private readonly CancellationTokenSource lifetime = new();
        private readonly SemaphoreSlim continuation = new(1, 1);
        private Task? worker;
        private string? workerFailure;
        private bool disposed;
        public BenchmarkState State => state;
        public void Start() { if (arm == "hybrid") worker = WorkAsync(); }
        private async Task WorkAsync()
        {
            try
            {
                while (!lifetime.IsCancellationRequested)
                {
                    ledger.EnsureOpen();
                    await using var scope = services.CreateAsyncScope();
                    if (!await scope.ServiceProvider.GetRequiredService<IDictionaryQueryProcessor>().ProcessNextAsync(lifetime.Token))
                        await Task.Delay(100, lifetime.Token);
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception e) { workerFailure = BenchmarkRunner.SafeFailure(e); }
        }
        public async Task<BenchmarkObservation> ExecuteAsync(BenchmarkCase test, CancellationToken token)
        {
            validateCase(test);
            if (direct is not null)
            {
                var directAnswer = await direct.ResolveAsync(test, token);
                return new(directAnswer.Owners.Count == 0 ? "not_found" : "resolved", directAnswer, false);
            }
            var watch = Stopwatch.StartNew();
            await using var scope = services.CreateAsyncScope();
            var p = scope.ServiceProvider;
            var store = p.GetRequiredService<IDictionaryResolutionStore>();
            var query = new DictionaryResolutionQuery(test.Query, test.QueryLanguage, "de", "en", "de-verb-v1", DateTime.UtcNow);
            var matches = await store.FindAsync(query, token);
            var cached = matches.Count > 0;
            decimal? first = cached ? (decimal)watch.Elapsed.TotalMilliseconds : null;
            string? failure = null;
            if (arm == "hybrid")
            {
                var operations = p.GetRequiredService<IDictionaryQueryOperations>();
                var request = new DictionaryResolutionRequest(test.Query, test.QueryLanguage, "de", "en");
                var start = await operations.StartAsync(request, DateTime.UtcNow, token);
                if (start.OperationId is { } id)
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (workerFailure is not null) throw new BenchmarkException(workerFailure);
                        var read = await operations.ReadAsync(id, null, token);
                        if (read.Matches.Count > 0) first ??= (decimal)watch.Elapsed.TotalMilliseconds;
                        var progress = read.Progress;
                        var page = DictionaryCorePageDto.From(progress);
                        if (page is { HasMore: true })
                        {
                            await continuation.WaitAsync(token);
                            try
                            {
                                var fresh = await operations.ReadAsync(id, null, token);
                                if (DictionaryCorePageDto.From(fresh.Progress) is { HasMore: true } next)
                                    await p.GetRequiredService<IDictionaryDetailsService>().ContinueCoreAsync(
                                        new(id, next.MembershipRevision, next.NextPageNumber), token);
                            }
                            finally { continuation.Release(); }
                        }
                        else if (progress?.IsCorePending != true
                            && (progress?.ExecutionState is "closed" or "suspended" || progress?.SupportedCoreState is "ready" or "partial"))
                        {
                            failure = progress?.SafeReasonCode;
                            // Read every membership page under the same watermark; never truncate to the first 16 owners.
                            var all = read.Matches.ToList(); var cursor = read.NextCursor;
                            while (cursor is not null)
                            { read = await operations.ReadAsync(id, cursor, token); all.AddRange(read.Matches); cursor = read.NextCursor; }
                            matches = all; break;
                        }
                        else if (progress is null) { failure = read.ReasonCode ?? "operation_unavailable"; break; }
                        await Task.Delay(100, token);
                    }
                }
                else { matches = start.Matches; failure = start.ReasonCode; }
                // Query-form membership can differ from the normalized owner operation: reread the actual query.
                if (test.QueryLanguage == "de") matches = await store.FindAsync(query with { UtcNow = DateTime.UtcNow }, token);
            }
            await using var db = new LexiLoopDbContext(target.Options);
            var answer = await BenchmarkDatabase.ProjectAsync(db, matches, test, token);
            return new(answer.Owners.Count == 0 ? "not_found" : "resolved", answer, cached, first, failure);
        }
        public async Task<IReadOnlyList<BenchmarkCall>> CallsAsync(CancellationToken token)
        {
            if (direct is not null) return direct.Calls;
            await using var db = new LexiLoopDbContext(target.Options);
            var attempts = await db.DictionaryQueryAttempts.AsNoTracking().Where(a => a.DispatchedAtUtc != null).ToArrayAsync(token);
            var jobs = await db.DictionaryQueryJobs.AsNoTracking().ToDictionaryAsync(j => j.Id, token);
            return attempts.Select(a => new BenchmarkCall(a.Id,
                a.RequestKind == DictionaryQueryRequestKind.InputCount ? "count" : "generation", a.ModelCode,
                a.State.ToString().ToLowerInvariant(), (decimal)((a.SettledAtUtc ?? DateTime.UtcNow) - a.DispatchedAtUtc!.Value).TotalMilliseconds,
                a.RequestKind == DictionaryQueryRequestKind.InputCount ? 0 : a.ActualInputTokens,
                a.RequestKind == DictionaryQueryRequestKind.InputCount ? 0 : a.ActualOutputTokens,
                a.RequestKind == DictionaryQueryRequestKind.InputCount ? 0 : a.ActualReasoningTokens,
                a.ReservedUsd, a.RequestKind == DictionaryQueryRequestKind.InputCount ? 0 : a.ActualUsd, a.CountedInputTokens,
                jobs[a.JobId].Stage.ToString(), jobs[a.JobId].SchemaVersion,
                a.AttemptNumber == 2 ? "verification" : "generation", a.JobId, a.CountAttemptId)
                { CacheUsage = ReadCacheReceipt(jobs[a.JobId], a) }).ToArray();
        }
        private static DictionaryAiCacheUsage? ReadCacheReceipt(DictionaryQueryJob job, DictionaryQueryAttempt attempt)
        {
            if (job.ContextJson is null || attempt.RequestKind != DictionaryQueryRequestKind.Generation
                || attempt.State != DictionaryQueryAttemptState.Settled) return null;
            using var context = JsonDocument.Parse(job.ContextJson);
            if (!context.RootElement.TryGetProperty("tokenBillingReceipts", out var envelope)) return null;
            var receipt = envelope.GetProperty("receipts").GetProperty(attempt.Id.ToString())
                .Deserialize<DictionaryAiTokenBillingReceipt>(BenchmarkProtocol.Json)!;
            if (receipt.AttemptId != attempt.Id || receipt.AttemptNumber != attempt.AttemptNumber
                || receipt.InputTokens != attempt.ActualInputTokens || receipt.OutputTokens != attempt.ActualOutputTokens
                || receipt.ReasoningTokens != attempt.ActualReasoningTokens || receipt.ActualUsd != attempt.ActualUsd)
                throw new BenchmarkException("cache_receipt_mismatch");
            receipt.Cache.Validate(receipt.InputTokens);
            return receipt.Cache;
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return; disposed = true;
            try
            {
                await lifetime.CancelAsync();
                if (worker is not null) await worker;
                await services.DisposeAsync();
            }
            finally
            {
                try
                {
                    if (budget is not null)
                    {
                        var value = budget.Current;
                        ledger.ImportHybrid(value.AccountedUsd, value.UnknownReservations > 0 || value.PendingReservations > 0);
                    }
                }
                finally { budget?.Dispose(); directHttp?.Dispose(); lifetime.Dispose(); continuation.Dispose(); closed(); }
            }
        }
    }
}
