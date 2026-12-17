using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.DictionaryEvaluation;

public static partial class EvaluationCommand
{
    private static async Task<int> ExecuteUnverifiedPilotAsync(string approvalPath)
    {
        var approval = JsonSerializer.Deserialize<DictionaryUnverifiedPilotApproval>(
            await File.ReadAllTextAsync(approvalPath), DictionaryEvaluationReferences.Json)
            ?? throw new InvalidOperationException("The explicit unverified pilot approval is missing.");
        approval.Validate(DateTime.UtcNow);
        approval.Policy.RequireMatchingExecutionModels();
        using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(20) })
            await approval.Policy.VerifyFxAsync(client, DateTime.UtcNow);
        var environment = Path.Combine(Directory.GetCurrentDirectory(), ".env");
        if (!File.Exists(environment)) environment = Path.Combine(Directory.GetCurrentDirectory(), "backend", ".env");
        if (File.Exists(environment)) DotNetEnv.Env.Load(environment);
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
            throw new InvalidOperationException("A backend-only provider credential is required.");
        var address = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 5129);
        try { address.Start(); }
        finally { address.Stop(); }
        using var deadline = new CancellationTokenSource(approval.ExpiresAtUtc - DateTime.UtcNow);
        var target = await DictionaryEvaluationDatabase.CreateAsync(deadline.Token);
        await target.PrepareUnverifiedPilotAsync(deadline.Token);
        var directory = Path.Combine(Path.GetTempPath(), "lexiloop-query-evaluation", approval.Policy.Budget.Id.ToString("N"));
        using var journal = DictionaryEvaluationApprovalJournal.OpenUnverifiedPilot(
            Path.Combine(directory, "approval.jsonl"), approval, DateTime.UtcNow);
        var budget = journal.BeginUnverifiedPilot();
        using var stop = deadline.Token.Register(budget.Stop);
        try
        {
            await using var app = BuildQueryApplication(target, budget, new OpenAiDictionaryCallLimiter(),
                "http://127.0.0.1:5129", unverifiedPilot: approval);
            app.Lifetime.ApplicationStopping.Register(budget.Stop);
            await WarmQueryAsync(app.Services, new DictionaryResolutionRequest("gehen", "de", "de", "en"), deadline.Token);
            await app.StartAsync(deadline.Token);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Status = "started", QualityStatus = "unverified", EvaluationsPassed = false,
                Address = "http://127.0.0.1:5129", target.DatabaseName, approval.ExpiresAtUtc,
                ApprovalId = approval.Policy.Budget.Id, budget.Current.MaximumUsd
            }, DictionaryEvaluationReferences.Json));
            try { await app.WaitForShutdownAsync(deadline.Token); }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
            finally
            {
                budget.Stop();
                await app.StopAsync();
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Status = "stopped", QualityStatus = "unverified", EvaluationsPassed = false,
                    Budget = budget.Current
                }, DictionaryEvaluationReferences.Json));
            }
        }
        finally
        {
            budget.Stop();
            journal.Stop();
        }
        return 0;
    }

    private static void MapUnverifiedPilotHealth(WebApplication app,
        DictionaryUnverifiedPilotApproval approval, OpenAiDictionaryRunBudget budget)
    {
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-LexiLoop-Quality"] = "unverified";
            await next(context);
        });
        app.MapGet("/health", () =>
        {
            var current = budget.Current;
            return Results.Ok(new
            {
                Target = "disposable", QualityStatus = "unverified", EvaluationsPassed = false,
                AiEnabled = DateTime.UtcNow < approval.ExpiresAtUtc && !current.IsStopped
                    && current.AccountedUsd < current.MaximumUsd
                    && app.Services.GetRequiredService<DictionaryQueryDispatchGate>().Ready
                    && app.Services.GetRequiredService<IDictionaryQueryAllocation>().IsActive,
                approval.ExpiresAtUtc, ApprovalId = approval.Policy.Budget.Id,
                Budget = current
            });
        });
    }
}

internal sealed class UnverifiedPilotLifetime(DictionaryUnverifiedPilotApproval approval,
    OpenAiDictionaryRunBudget budget, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var remaining = approval.ExpiresAtUtc - DateTime.UtcNow;
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            budget.Stop();
            lifetime.StopApplication();
        }
    }
}

