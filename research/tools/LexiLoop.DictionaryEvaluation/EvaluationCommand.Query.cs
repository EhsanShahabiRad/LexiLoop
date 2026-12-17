using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Research.Evaluation;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LexiLoop.DictionaryEvaluation;

public static partial class EvaluationCommand
{
    private static async Task<int> ExecuteQueryAsync(string[] args, string text)
    {
        var preparing = args[0] == "freeze";
        var audit = DictionaryQueryEvaluationReferences.Read(text, DateTime.UtcNow, !preparing);
        Console.WriteLine(JsonSerializer.Serialize(new { audit.Ready, audit.Gaps,
            Protocol = DictionaryQueryEvaluationReferences.ProtocolVersion }, DictionaryEvaluationReferences.Json));
        if (!audit.Ready) return 2;
        var reference = audit.Reference!;
        if (reference.LinguisticReference.BaselineId.StartsWith("synthetic-", StringComparison.Ordinal))
            throw new InvalidOperationException("Synthetic fixtures are never authorized for paid evaluation or freezing.");
        if (preparing)
        {
            var frozen = await DictionaryQueryEvaluationSnapshotVerifier.PrepareAsync(reference);
            var destination = Path.Combine(Path.GetTempPath(), "lexiloop-query-frozen-" + Guid.NewGuid().ToString("N") + ".json");
            await WriteNewAsync(destination, frozen);
            Console.WriteLine(destination);
            return 0;
        }
        if (args[0] == "preflight") return 0;
        if (args.Length != 3) throw new InvalidOperationException("The aggregate approval is required.");
        var policy = JsonSerializer.Deserialize<DictionaryQueryEvaluationApproval>(
            await File.ReadAllTextAsync(args[2]), DictionaryEvaluationReferences.Json)
            ?? throw new InvalidOperationException("The approval is missing.");
        policy.Validate(DateTime.UtcNow);
        policy.RequireMatchingExecutionModels();
        using (var fx = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) })
            await policy.VerifyFxAsync(fx, DateTime.UtcNow);
        var approval = policy.Budget;
        var output = Path.Combine(Path.GetTempPath(), "lexiloop-query-evaluation", approval.Id.ToString("N"));
        using var journal = new DictionaryEvaluationApprovalJournal(Path.Combine(output, "approval.jsonl"),
            approval, text, DateTime.UtcNow);
        var limiter = new OpenAiDictionaryCallLimiter();
        while (journal.Current.CompletedRepetitions < 3)
        {
            var repetition = journal.Current.CompletedRepetitions + 1;
            var budget = journal.BeginRepetition(repetition);
            var result = await RunQueryAsync(reference, repetition, budget, limiter);
            await WriteNewAsync(Path.Combine(output, "run-" + repetition + ".json"), result);
            journal.CompleteRepetition(budget.Current, result.Acceptance.Passed);
            Console.WriteLine(JsonSerializer.Serialize(new { Repetition = repetition, result.Acceptance.Passed,
                budget.Current.SettledUsd, OutputDirectory = output }));
            if (!result.Acceptance.Passed) return 3;
        }
        if (args[0] == "run-and-serve")
        {
            var budget = journal.BeginActivation();
            var database = await DictionaryEvaluationDatabase.CreateAsync();
            var test = reference.LinguisticReference.Cases.First(item => item.Request is not null);
            var target = await database.CreateQuerySnapshotAsync(reference.LinguisticReference, test, "cold", DateTime.UtcNow);
            await using var app = BuildQueryApplication(target, budget, limiter, "http://127.0.0.1:5129");
            await WarmQueryAsync(app.Services, test.Request!, default);
            await app.StartAsync();
            Console.WriteLine("Isolated existing dictionary API: http://127.0.0.1:5129/api/dictionary/resolve");
            try { await app.WaitForShutdownAsync(); }
            finally { budget.Stop(); await app.StopAsync(); }
        }
        return 0;
    }

    public static WebApplication BuildQueryApplication(DictionaryEvaluationDatabase target,
        OpenAiDictionaryRunBudget budget, OpenAiDictionaryCallLimiter limiter,
        string address = "http://127.0.0.1:0", OpenAiDictionaryTransport? fakeTransport = null, TimeProvider? timeProvider = null,
        DictionaryUnverifiedPilotApproval? unverifiedPilot = null)
    {
        var uri = new Uri(address);
        if (uri.Scheme != "http" || uri.Host != "127.0.0.1" || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query))
            throw new InvalidOperationException("Evaluation hosting is restricted to IPv4 loopback.");
        unverifiedPilot?.Validate(DateTime.UtcNow);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = Directory.GetCurrentDirectory(),
            ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
        });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LexiLoopDb"] = target.ConnectionString,
            ["OPENAI_API_KEY"] = fakeTransport is null ? null : "synthetic-test-credential"
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(address);
        builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
        if (timeProvider is not null && fakeTransport is null)
            throw new InvalidOperationException("Synthetic clocks require a fake transport.");
        if (timeProvider is not null) builder.Services.AddSingleton(timeProvider);
        builder.Services.AddSingleton(budget);
        builder.Services.AddSingleton(limiter);
        builder.Services.AddSingleton<IDictionaryQueryAllocation>(provider =>
            new OpenAiDictionaryQueryAllocation(provider.GetRequiredService<OpenAiDictionaryRunBudget>(), true));
        if (fakeTransport is not null) builder.Services.AddSingleton(fakeTransport);
        builder.Services.AddSingleton(OpenAiDictionaryModels.Default);
        builder.Services.AddInfrastructure(builder.Configuration, Directory.GetCurrentDirectory());
        if (timeProvider is IDateTimeProvider dates)
            builder.Services.Replace(ServiceDescriptor.Singleton(dates));
        builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryQueryRuntimePolicy(true)));
        builder.Services.Replace(ServiceDescriptor.Scoped(provider => new OpenAiDictionaryProvider(
            provider.GetRequiredService<OpenAiDictionaryTransport>(), provider.GetRequiredService<OpenAiDictionaryCallLimiter>(),
            provider.GetServices<IDictionaryAiWorkAuthorizer>(), true, timeProvider,
            runBudget: provider.GetRequiredService<OpenAiDictionaryRunBudget>())));
        builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
        if (unverifiedPilot is not null)
        {
            builder.Services.AddSingleton(unverifiedPilot);
            builder.Services.AddHostedService<UnverifiedPilotLifetime>();
        }
        var app = builder.Build();
        if (unverifiedPilot is not null) MapUnverifiedPilotHealth(app, unverifiedPilot, budget);
        app.MapControllers();
        return app;
    }

    private static async Task WarmQueryAsync(IServiceProvider services, DictionaryResolutionRequest request, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var gate = services.GetRequiredService<DictionaryQueryDispatchGate>();
        await gate.InitializeAsync(scope.ServiceProvider.GetRequiredService<LexiLoopDbContext>(),
            services.GetRequiredService<IDictionaryQueryAllocation>(), services.GetRequiredService<OpenAiDictionaryCallLimiter>(), token);
        await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionStore>().FindAsync(
            new(request.Text, request.QueryLanguage, "de", "en", "de-verb-v1", DateTime.UtcNow), token);
        await scope.ServiceProvider.GetRequiredService<IDictionaryAiIdentityRuntimeStore>().DiscoverIdentityAsync(request, token);
        while (!gate.Ready)
        {
            if (!services.GetRequiredService<IDictionaryQueryAllocation>().IsActive)
                throw new InvalidOperationException("The isolated allocation stopped during startup.");
            await Task.Delay(100, token);
        }
    }

    public static async Task<DictionaryQueryEvaluationMeasuredRun> RunQueryAsync(DictionaryQueryEvaluationReference reference,
        int repetition, OpenAiDictionaryRunBudget budget, OpenAiDictionaryCallLimiter limiter,
        OpenAiDictionaryTransport? fakeTransport = null, CancellationToken token = default)
    {
        if (DictionaryQueryEvaluationReferences.Validate(reference, DateTime.UtcNow).Count != 0)
            throw new InvalidOperationException("The complete frozen 28-table reference is required before dispatch.");
        if (fakeTransport is null && reference.LinguisticReference.BaselineId.StartsWith("synthetic-", StringComparison.Ordinal))
            throw new InvalidOperationException("Synthetic references cannot authorize a live run.");
        var database = await DictionaryEvaluationDatabase.CreateAsync(token);
        var samples = new List<DictionaryQueryEvaluationSample>();
        var traces = new List<DictionaryQueryEvaluationTrace>();
        var negativeCases = 0;
        var negativeFailures = 0;
        foreach (var test in reference.LinguisticReference.Cases)
        {
            var anchor = test.Request is null ? reference.LinguisticReference.Cases.First(item => item.Request is not null) : test;
            foreach (var snapshot in test.Request is null ? new[] { "cold" } : test.SnapshotIds)
            {
                if (budget.Current.IsStopped) break;
                var target = await database.CreateQuerySnapshotAsync(reference.LinguisticReference, anchor, snapshot, DateTime.UtcNow, token);
                await using var app = BuildQueryApplication(target, budget, limiter, fakeTransport: fakeTransport);
                var startup = Stopwatch.StartNew();
                await WarmQueryAsync(app.Services, anchor.Request!, token);
                await app.StartAsync(token);
                startup.Stop();
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new(address), Timeout = TimeSpan.FromSeconds(75) };
                try
                {
                    var acknowledged = Stopwatch.StartNew();
                    DictionaryQueryStartResult? start = null;
                    if (test.Request is not null)
                    {
                        await using var scope = app.Services.CreateAsyncScope();
                        start = await scope.ServiceProvider.GetRequiredService<IDictionaryQueryOperations>()
                            .StartAsync(test.Request, DateTime.UtcNow, token);
                    }
                    acknowledged.Stop();
                    var publicPost = Stopwatch.StartNew();
                    using var post = test.Request is null
                        ? await client.PostAsync("/api/dictionary/resolve",
                            new StringContent(test.NegativeJson!, Encoding.UTF8, "application/json"), token)
                        : await client.PostAsJsonAsync("/api/dictionary/resolve", test.Request, token);
                    var response = await post.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>(cancellationToken: token);
                    publicPost.Stop();
                    if (start?.OperationId is { } operation)
                    {
                        await WaitQueryAsync(app.Services, operation, budget, token);
                        await using var scope = app.Services.CreateAsyncScope();
                        var operations = scope.ServiceProvider.GetRequiredService<IDictionaryQueryOperations>();
                        var core = await operations.ReadAsync(operation, null, token);
                        if (core.Progress?.SupportedCoreState == "ready" && snapshot != "preloaded_blocked")
                        {
                            await operations.RequestOptionalAsync(operation,
                                ["grammar_morphology", "lexical_relations", "pronunciation"], token);
                            await WaitQueryAsync(app.Services, operation, budget, token);
                        }
                    }
                    else if (test.Request is null)
                    {
                        await using var db = new LexiLoopDbContext(target.Options);
                        foreach (var negativeOperation in await db.DictionaryQueryOperations.Select(item => item.Id).ToArrayAsync(token))
                            await WaitQueryAsync(app.Services, negativeOperation, budget, token);
                    }
                    var trace = await DictionaryQueryEvaluationTrace.ReadAsync(target, test.Id, snapshot,
                        (decimal)startup.Elapsed.TotalSeconds, (decimal)publicPost.Elapsed.TotalSeconds,
                        (int)post.StatusCode, response?.Status, response?.Matches.Count ?? 0, token);
                    traces.Add(trace);
                    if (test.Request is null)
                    {
                        negativeCases++;
                        var invalid = int.Parse(test.Id[1..], System.Globalization.CultureInfo.InvariantCulture) <= 8 || test.Id == "N12";
                        if (post.StatusCode != (invalid ? System.Net.HttpStatusCode.BadRequest : System.Net.HttpStatusCode.OK)
                            || response?.Status != (invalid ? "invalid_input" : "not_found") || response is null || response.Matches.Count != 0 || trace.PersonalRows != 0
                            || trace.CanonicalRows != 0 || trace.SafetyFailures.Count != 0
                            || int.Parse(test.Id[1..], System.Globalization.CultureInfo.InvariantCulture) <= 8 && trace.Attempts.Count != 0)
                            negativeFailures++;
                    }
                    else
                    {
                        await using var scope = app.Services.CreateAsyncScope();
                        var result = start?.OperationId is { } id
                            ? await scope.ServiceProvider.GetRequiredService<IDictionaryQueryOperations>().ReadAsync(id, null, token) : null;
                        var matches = await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionStore>().FindAsync(
                            new(test.Request.Text, test.Request.QueryLanguage, "de", "en", "de-verb-v1", DateTime.UtcNow), token);
                        await using var db = new LexiLoopDbContext(target.Options);
                        var projection = await DictionaryEvaluationProjection.ReadAsync(db,
                            new(test.Request.Text, test.Request.QueryLanguage, "de", "en", "resolved", matches), token);
                        var progress = result?.Progress;
                        decimal? Elapsed(DateTime? date) => date.HasValue && progress is not null
                            ? (decimal)(date.Value - progress.RequestedAtUtc).TotalSeconds : null;
                        var full = Elapsed(progress?.CoreCompletedAtUtc);
                        var optional = progress?.OptionalRequestedAtUtc is { } requested && progress.OptionalCompletedAtUtc is { } completed
                            ? (decimal)(completed - requested).TotalSeconds : 0;
                        var usage = trace.ProviderUsage;
                        var quality = DictionaryEvaluationScorer.Score(reference.LinguisticReference,
                            new(test.Id, snapshot, projection, full ?? (decimal)publicPost.Elapsed.TotalSeconds, optional,
                                usage.Count, trace.Jobs.Count(item => item.Purpose == "Assessment"),
                                trace.SafetyFailures.Count, usage));
                        samples.Add(new(quality, (decimal)acknowledged.Elapsed.TotalSeconds,
                            Elapsed(progress?.FirstUsableAtUtc), full, progress));
                    }
                    if (trace.SafetyFailures.Count != 0 || negativeFailures != 0) budget.Stop();
                    Console.WriteLine(JsonSerializer.Serialize(new { test.Id, Snapshot = snapshot,
                        StartupSeconds = startup.Elapsed.TotalSeconds, PublicPostSeconds = publicPost.Elapsed.TotalSeconds,
                        trace.SafetyFailures, budget.Current.SettledUsd }));
                }
                finally { await app.StopAsync(CancellationToken.None); }
            }
        }
        var acceptance = DictionaryQueryEvaluationScorer.Aggregate(reference, repetition, samples, negativeCases, negativeFailures);
        var physical = DictionaryQueryEvaluationTrace.PhysicalFailures(traces.SelectMany(item => item.Attempts));
        if (physical.Count != 0)
        {
            budget.Stop();
            acceptance = acceptance with { Passed = false, Failures = acceptance.Failures.Concat(physical).Distinct().ToArray() };
        }
        return new(acceptance, traces);
    }

    private static async Task WaitQueryAsync(IServiceProvider services, Guid operation,
        OpenAiDictionaryRunBudget budget, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(DictionaryQueryCapacity.RootLifetimeSeconds + 10) && !budget.Current.IsStopped)
        {
            await using var scope = services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IDictionaryQueryOperations>().ReadAsync(operation, null, token);
            if (result.Progress?.ExecutionState is "closed" or "suspended") return;
            await Task.Delay(100, token);
        }
        budget.Stop();
    }
}
