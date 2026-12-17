using System.Text.Json;
using LexiLoop.Research.Evaluation;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.DictionaryEvaluation;

public static partial class EvaluationCommand
{
    private static async Task<int> ExecuteBenchmarkAsync(string[] args)
    {
        if (args.Length < 2) throw new BenchmarkException("benchmark_arguments_required");
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler stop = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += stop;
        try
        {
            if (args[0] is "benchmark-run-unstarted" or "benchmark-run-unstarted-evidence")
            {
                if (args.Length != 4) throw new BenchmarkException("benchmark_continuation_arguments_required");
                var approval = await Read<BenchmarkApproval>(args[1]);
                approval.Validate(DateTime.UtcNow);
                var source = await Read<BenchmarkRun>(args[2]);
                BenchmarkContinuation.ValidateApproval(source, approval);
                var output = Path.GetFullPath(args[3]);
                var journals = Path.Combine(output, "journals-" + approval.Id.ToString("N"));
                var evidenceEnabled = args[0] == "benchmark-run-unstarted-evidence";
                var evidence = evidenceEnabled ? new BenchmarkEvidenceArchive(Path.Combine(journals, "wire-evidence-v1")) : null;
                await using var factory = new BenchmarkLiveFactory(approval, () => Environment.GetEnvironmentVariable("OPENAI_API_KEY"), journals, evidence);
                var runId = Guid.NewGuid();
                var checkpoint = evidenceEnabled ? new BenchmarkCheckpoint(Path.Combine(journals, "checkpoint-v1")) : null;
                if (checkpoint is not null) await checkpoint.InitializeAsync(runId, approval.Plan, factory.Settings, BenchmarkContinuation.UnstartedOrders(source));
                using var watcherLifetime = new CancellationTokenSource();
                var watcher = checkpoint?.WatchCancellationAsync(cancellation, watcherLifetime.Token) ?? Task.CompletedTask;
                try
                {
                    var run = await new BenchmarkRunner(checkpoint: checkpoint).RunUnstartedAsync(source, factory, runId, cancellation.Token);
                    await BenchmarkExport.WriteAsync(run, output);
                    Console.WriteLine(Path.Combine(output, run.RunId.ToString("N")));
                    return run.Failure is null && !run.Cancelled ? 0 : 3;
                }
                finally { await watcherLifetime.CancelAsync(); await watcher; }
            }
            if (args[0] is "benchmark-run" or "benchmark-run-evidence" or "benchmark-run-selected-evidence")
            {
                var selected = args[0] == "benchmark-run-selected-evidence";
                if (args.Length != (selected ? 4 : 3)) throw new BenchmarkException("benchmark_output_required");
                var approval = await Read<BenchmarkApproval>(args[1]);
                approval.Validate(DateTime.UtcNow);
                var selection = selected ? await Read<BenchmarkInterruptedSelection>(args[2]) : null;
                selection?.ValidateApproval(approval);
                var output = Path.GetFullPath(args[^1]);
                var journals = Path.Combine(output, "journals-" + approval.Id.ToString("N"));
                // AddInfrastructure loads backend .env; credential lookup stays deferred and backend-only.
                var evidenceEnabled = args[0] != "benchmark-run";
                var evidence = evidenceEnabled ? new BenchmarkEvidenceArchive(Path.Combine(journals, "wire-evidence-v1")) : null;
                await using var factory = new BenchmarkLiveFactory(approval, () => Environment.GetEnvironmentVariable("OPENAI_API_KEY"), journals, evidence);
                var runId = Guid.NewGuid();
                var checkpoint = evidenceEnabled ? new BenchmarkCheckpoint(Path.Combine(journals, "checkpoint-v1")) : null;
                if (checkpoint is not null) await checkpoint.InitializeAsync(runId,approval.Plan,factory.Settings,selection?.UnstartedOrders());
                using var watcherLifetime = new CancellationTokenSource();
                var watcher = checkpoint?.WatchCancellationAsync(cancellation,watcherLifetime.Token) ?? Task.CompletedTask;
                try
                {
                    var runner = new BenchmarkRunner(checkpoint: checkpoint);
                    var run = selection is null ? await runner.RunAsync(approval.Plan,factory,runId,cancellation.Token)
                        : await runner.RunSelectedAsync(selection,factory,runId,cancellation.Token);
                    await BenchmarkExport.WriteAsync(run,output);
                    Console.WriteLine(Path.Combine(output,run.RunId.ToString("N")));
                    return run.Failure is null && !run.Cancelled ? 0 : 3;
                }
                finally { await watcherLifetime.CancelAsync(); await watcher; }
            }
            if (args[0] == "benchmark-unstarted-validate")
            {
                if (args.Length != 2) throw new BenchmarkException("benchmark_arguments_required");
                var source = await Read<BenchmarkRun>(args[1]);
                var orders = BenchmarkContinuation.UnstartedOrders(source).Order().ToArray();
                Console.WriteLine(JsonSerializer.Serialize(new { valid = true, source.RunId,
                    unstarted = orders.Length, originalOrders = orders, paidAuthorized = false }, BenchmarkProtocol.Json));
                return 0;
            }
            if (args[0] == "benchmark-fixture-verify")
            {
                if (args.Length != 3) throw new BenchmarkException("benchmark_output_required");
                var template = await Read<BenchmarkApproval>(args[1]);
                if (template.AllowPaidProvider) throw new BenchmarkException("provider_free_template_required");
                var output = Path.GetFullPath(args[2]);
                var result = await BenchmarkFixtureVerification.VerifyAsync(template,
                    Path.Combine(Path.GetTempPath(), "lexiloop-fixture-journals-" + Guid.NewGuid().ToString("N")), cancellation.Token);
                await using var file = new FileStream(output, FileMode.CreateNew);
                await JsonSerializer.SerializeAsync(file, result, BenchmarkProtocol.Json);
                Console.WriteLine("Provider-free disposable fixture verification completed.");
                return 0;
            }
            if (args[0] == "benchmark-selection-validate")
            {
                if (args.Length != 2) throw new BenchmarkException("benchmark_arguments_required");
                var source = await Read<BenchmarkInterruptedSelection>(args[1]);
                var orders = source.UnstartedOrders().Order().ToArray();
                Console.WriteLine(JsonSerializer.Serialize(new { valid=true, source.InitializedPrefix,
                    unstarted=orders.Length, first=orders[0], last=orders[^1], paidAuthorized=false },BenchmarkProtocol.Json));
                return 0;
            }
            var plan = await Read<BenchmarkPlan>(args[1]); BenchmarkValidation.Plan(plan);
            if (args[0] == "benchmark-validate" && args.Length == 2)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { valid = true, plan.Id, plan.ReferenceStatus,
                    trials = plan.Repetitions * plan.Scenarios.Count * plan.Cases.Count * plan.Arms.Count }, BenchmarkProtocol.Json));
                return 0;
            }
            if (args[0] == "benchmark-prepare" && args.Length == 3)
            {
                var location = new DirectoryInfo(Directory.GetCurrentDirectory());
                while (location is not null)
                {
                    var env = Path.Combine(location.FullName, "backend", ".env");
                    if (File.Exists(env)) { DotNetEnv.Env.NoClobber().Load(env); break; }
                    location = location.Parent;
                }
                // Environment settings may be supplied by the normal backend launcher. No secrets enter this file.
                var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
                var mapping = BenchmarkModelProfile.FromConfiguration(configuration, "MAPPING");
                var content = BenchmarkModelProfile.FromConfiguration(configuration, "CONTENT");
                var approval = new BenchmarkApproval(Guid.NewGuid(), plan, mapping, content, content, 0,
                    DateTime.UtcNow.AddHours(4), false, false);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
                await using var stream = new FileStream(Path.GetFullPath(args[2]), FileMode.CreateNew);
                await JsonSerializer.SerializeAsync(stream, approval, BenchmarkProtocol.Json);
                Console.WriteLine("Prepared a non-authorizing template. Review plan, evidence, profiles, USD budget, expiry and both permissions.");
                return 0;
            }
            if (args[0] == "benchmark-demo" && args.Length == 3)
            {
                await using var factory = new BenchmarkDemoFactory();
                var run = await new BenchmarkRunner().RunAsync(plan, factory, Guid.NewGuid(), cancellation.Token);
                await BenchmarkExport.WriteAsync(run, args[2]);
                Console.WriteLine(Path.Combine(Path.GetFullPath(args[2]), run.RunId.ToString("N")));
                return run.Failure is null && !run.Cancelled ? 0 : 3;
            }
            throw new BenchmarkException("invalid_benchmark_command");
        }
        finally { Console.CancelKeyPress -= stop; }
        static async Task<T> Read<T>(string file) => JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(file), BenchmarkProtocol.Json)
            ?? throw new BenchmarkException("invalid_benchmark_file");
    }
}
