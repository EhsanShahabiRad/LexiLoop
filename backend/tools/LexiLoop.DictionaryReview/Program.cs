using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

if (args.Length == 0 || args[0] is "--help" or "help")
{
    Console.WriteLine("""
        Private local dictionary review (disabled by default; authenticated allowlisted Windows SID required).
        list [offset] [take]
        show <proposalId>
        edit <proposalId> <expectedVersion> <commandId> <observationId> <patchFile> [reason]
        confirm <proposalId> <expectedVersion> <commandId> <observationId> <reason>
        approve <proposalId> <expectedVersion> <commandId> <draftId> [reason]
        apply <proposalId> <expectedVersion> <commandId> <draftId> [reason]
        deny <proposalId> <expectedVersion> <commandId> <reason>
        Run from the repository root. Patch JSON uses lexiloop-correction-review-v1.
        Approve never applies. Retry using the same commandId and exact input.
        Confirm prepares an unchanged-data uncertainty draft; separate approve and apply with a reason are required.
        Resolving uncertainty never certifies completeness; the next eligible search requests a new assessment.
        """);
    return 0;
}
try
{
    var reviewer = new WindowsDictionaryCorrectionReviewer();
    _ = reviewer.RequireAuthorized(); // Deny before reading patches, credentials or database state.
    var services = new ServiceCollection();
    services.AddSingleton<IDictionaryCorrectionReviewer>(reviewer);
    services.AddLocalDictionaryCorrectionReview(new ConfigurationBuilder().AddEnvironmentVariables().Build(),
        Path.Combine(Directory.GetCurrentDirectory(), "backend/src/LexiLoop.Api"));
    using var provider = services.BuildServiceProvider();
    using var scope = provider.CreateScope();
    var service = scope.ServiceProvider.GetRequiredService<DictionaryCorrectionReviewService>();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    object? result;
    if (args[0] == "list" && args.Length <= 3)
        result = await service.ListAsync(args.Length > 1 ? int.Parse(args[1]) : 0,
            args.Length > 2 ? int.Parse(args[2]) : 25, deadline.Token);
    else if (args[0] == "show" && args.Length == 2)
        result = await service.ShowAsync(Guid.Parse(args[1]), deadline.Token);
    else if (args[0] == "confirm" && args.Length == 6)
        result = await service.ExecuteAsync(new(Guid.Parse(args[3]), Guid.Parse(args[1]), int.Parse(args[2]),
            DictionaryCorrectionReviewAction.Edited, Guid.Parse(args[4]),
            Patch: DictionaryCorrectionReviewPatch.Confirmation, Reason: args[5]), deadline.Token);
    else
    {
        var action = args[0] switch
        {
            "edit" => DictionaryCorrectionReviewAction.Edited, "approve" => DictionaryCorrectionReviewAction.Approved,
            "deny" => DictionaryCorrectionReviewAction.Denied, "apply" => DictionaryCorrectionReviewAction.Applied,
            _ => throw new ArgumentException("Unknown review command. Use --help.")
        };
        if (action == DictionaryCorrectionReviewAction.Edited && args.Length is not (6 or 7)
            || action == DictionaryCorrectionReviewAction.Denied && args.Length != 5
            || action is DictionaryCorrectionReviewAction.Approved or DictionaryCorrectionReviewAction.Applied && args.Length is not (5 or 6))
            throw new ArgumentException("Invalid command arguments. Use --help.");
        string? patch = null;
        if (action == DictionaryCorrectionReviewAction.Edited)
        {
            await using var stream = File.OpenRead(args[5]);
            if (stream.Length > 65536) throw new ArgumentException("Patch exceeds 65536 bytes.");
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
            var buffer = new char[65537];
            var count = await reader.ReadBlockAsync(buffer.AsMemory(), deadline.Token);
            if (count > 65536 || !reader.EndOfStream) throw new ArgumentException("Patch exceeds the bounded input size.");
            patch = new string(buffer, 0, count);
        }
        result = await service.ExecuteAsync(new(Guid.Parse(args[3]), Guid.Parse(args[1]), int.Parse(args[2]), action,
            action == DictionaryCorrectionReviewAction.Edited ? Guid.Parse(args[4]) : null,
            action is DictionaryCorrectionReviewAction.Approved or DictionaryCorrectionReviewAction.Applied ? Guid.Parse(args[4]) : null,
            patch, action == DictionaryCorrectionReviewAction.Denied ? args[4]
                : args.Length > (action == DictionaryCorrectionReviewAction.Edited ? 6 : 5) ? args[^1] : null), deadline.Token);
    }
    var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
    json.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
    Console.WriteLine(JsonSerializer.Serialize(result, json));
    return 0;
}
catch (UnauthorizedAccessException e) { Console.Error.WriteLine(e.Message); return 2; }
catch (System.Data.Common.DbException) { Console.Error.WriteLine("Review database unavailable. No confirmed receipt; retry the same command ID and input."); return 1; }
catch (IOException) { Console.Error.WriteLine("The bounded patch file could not be read."); return 1; }
catch (DictionaryAiContractException) { Console.Error.WriteLine("Reviewed content violates the existing dictionary contract."); return 1; }
catch (DictionaryAiProviderException) { Console.Error.WriteLine("Current dictionary context is unavailable or exceeds the approved review bounds."); return 1; }
catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException
    or JsonException or OperationCanceledException)
{
    // Database/provider inner exception text can contain local connection details. Keep it private.
    Console.Error.WriteLine(e is OperationCanceledException ? "Review command timed out or was canceled."
        : e.InnerException is not null ? "Review failed; no confirmed receipt. Retry the exact command ID/input or inspect current state." : e.Message);
    return 1;
}
