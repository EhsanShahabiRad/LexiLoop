using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    public async Task SettleGenerationWithCacheAsync(Guid attemptId, int inputTokens, int outputTokens,
        int reasoningTokens, decimal actualUsd, DictionaryAiCacheUsage cache, CancellationToken token)
    {
        cache.Validate(inputTokens);
        if (!models.PromptCaching && !cache.IsEmpty) throw new DictionaryAiProviderException("usage_mismatch");
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var attempt = await OwnedAttemptAsync(db, attemptId, token);
        var job = await db.DictionaryQueryJobs.SingleAsync(item => item.Id == attempt.JobId, token);
        var expected = Math.Ceiling(RecordedModelProfile(attempt, job).Cost(inputTokens, outputTokens, cache)
            * 100000000m) / 100000000m;
        if (actualUsd != expected) throw new DictionaryAiProviderException("usage_mismatch");
        attempt.SettleGeneration(inputTokens, outputTokens, reasoningTokens, actualUsd, clock.UtcNow);
        if (models.ResearchExecution)
        {
            var context = JsonNode.Parse(job.ContextJson!)!.AsObject();
            _ = WithoutTokenBilling(context.ToJsonString(Json));
            var envelope = context["tokenBillingReceipts"] as JsonObject;
            if (envelope is null)
            {
                envelope = new() { ["schemaVersion"] = "dictionary-token-billing-v1", ["receipts"] = new JsonObject() };
                context["tokenBillingReceipts"] = envelope;
            }
            var receipts = envelope["receipts"]!.AsObject();
            var key = attemptId.ToString();
            if (receipts.ContainsKey(key)) throw new DictionaryAiProviderException("usage_mismatch");
            receipts[key] = JsonSerializer.SerializeToNode(new DictionaryAiTokenBillingReceipt(attemptId,
                attempt.AttemptNumber, inputTokens, outputTokens, reasoningTokens, cache.CachedInputTokens,
                cache.CacheWrite30mTokens, actualUsd), Json);
            var stored = context.ToJsonString(Json);
            _ = WithoutTokenBilling(stored);
            BoundedJson(stored, 262144);
            if (!await QueryStorageFitsAsync(db, stored, token)) throw new DictionaryAiProviderException("context_limit");
            job.RecordTokenBillingEvidence(stored);
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
    }

    private static string WithoutTokenBilling(string text)
    {
        var context = JsonNode.Parse(text)!.AsObject();
        if (context["tokenBillingReceipts"] is { } node)
        {
            if (context["researchExecution"]?["version"]?.GetValue<string>() != "dictionary-optimization-execution-v1"
                || node is not JsonObject envelope || envelope.Count != 2
                || envelope["schemaVersion"]?.GetValue<string>() != "dictionary-token-billing-v1"
                || envelope["receipts"] is not JsonObject receipts || receipts.Count is < 1 or > 2)
                throw new DictionaryAiProviderException("context_changed");
            foreach (var (key, value) in receipts)
            {
                string[] fields = ["attemptId", "attemptNumber", "inputTokens", "outputTokens", "reasoningTokens",
                    "cachedInputTokens", "cacheWrite30mTokens", "actualUsd"];
                if (value is not JsonObject item || item.Count != fields.Length || item.Any(p => !fields.Contains(p.Key)))
                    throw new DictionaryAiProviderException("context_changed");
                var receipt = item.Deserialize<DictionaryAiTokenBillingReceipt>(Json)!;
                if (!Guid.TryParse(key, out var id) || id != receipt.AttemptId || id == Guid.Empty
                    || receipt.AttemptNumber is not (1 or 2) || receipt.InputTokens is < 1 or > 16384
                    || receipt.OutputTokens is < 0 or > 16384 || receipt.ReasoningTokens < 0
                    || receipt.ReasoningTokens > receipt.OutputTokens || receipt.ActualUsd < 0)
                    throw new DictionaryAiProviderException("context_changed");
                var role = receipt.AttemptNumber == 2 ? "verification" : "generation";
                var profile = context["providerPolicy"]?[role]?.Deserialize<OpenAiDictionaryModelProfile>(Json)
                    ?? throw new DictionaryAiProviderException("context_changed");
                if (profile.InputUsdPerToken <= 0 || profile.OutputUsdPerToken <= 0
                    || !receipt.Cache.IsEmpty && context["researchExecution"]?["promptCaching"]?.GetValue<bool>() != true
                    || receipt.ActualUsd != Math.Ceiling(profile.Cost(receipt.InputTokens, receipt.OutputTokens, receipt.Cache)
                        * 100000000m) / 100000000m)
                    throw new DictionaryAiProviderException("context_changed");
            }
            context.Remove("tokenBillingReceipts");
        }
        return context.ToJsonString(Json);
    }
}
