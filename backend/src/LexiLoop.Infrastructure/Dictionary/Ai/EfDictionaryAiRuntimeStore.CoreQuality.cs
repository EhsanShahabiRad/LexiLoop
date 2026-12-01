using System.Data;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryAiCoreQualityJournal
{
    private const string QualityEvidenceSchema = "lexiloop-core-quality-evidence-v1";

    private static string WithoutCoreQuality(string context)
    {
        var value = JsonNode.Parse(context)!.AsObject();
        if (value["qualityGate"] is { } quality)
        {
            string[] fields = ["schemaVersion", "workItemId", "parentSchemaVersion", "wireSchemaVersion",
                "promptVersion", "limitsVersion", "state", "candidate", "verification", "updatedAtUtc"];
            if (quality is not JsonObject evidence || evidence.Count != fields.Length
                || evidence.Any(item => !fields.Contains(item.Key))
                || evidence["schemaVersion"]?.GetValue<string>() != QualityEvidenceSchema
                || evidence["wireSchemaVersion"]?.GetValue<string>() != DictionaryAiCoreQualityContract.SchemaVersion
                || evidence["promptVersion"]?.GetValue<string>() != DictionaryAiCoreQualityContract.PromptVersion
                || evidence["limitsVersion"]?.GetValue<string>() != DictionaryAiCoreQualityContract.LimitsVersion
                || evidence["parentSchemaVersion"]?.GetValue<string>() != value["request"]?["schemaVersion"]?.GetValue<string>()
                || evidence["state"]?.GetValue<string>() is not ("prepared" or "passed" or "review")
                || evidence["candidate"] is not JsonObject
                || Encoding.UTF8.GetByteCount(evidence.ToJsonString(Json)) > DictionaryAiCoreQualityContract.MaximumEvidenceBytes)
                throw new DictionaryAiProviderException("context_changed");
        }
        value.Remove("qualityGate");
        return value.ToJsonString(Json);
    }

    public async Task RecordCoreQualityAsync(DictionaryAiStageWork work, object candidate,
        DictionaryAiCoreQualityResult? verification, CancellationToken token)
    {
        var request = DictionaryAiCoreQualityContract.Create(work, candidate);
        if (verification is not null) new DictionaryAiCoreQualityContract().ValidateResult(request, verification);
        if (!queryWorks.TryGetValue(work.Permit.WorkItemId, out var owned)) return;
        if (!ReferenceEquals(work, owned.Work)) throw new DictionaryAiProviderException("work_not_owned");
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockAsync(db, token);
        var (_, job) = await ValidateQueryWorkAsync(db, owned, token);
        var generation = await db.DictionaryQueryAttempts.Where(item => item.JobId == job.Id
            && item.RequestKind == DictionaryQueryRequestKind.Generation).OrderBy(item => item.AttemptNumber).ToArrayAsync(token);
        if (verification is null && (generation.Length != 1 || generation[0].State != DictionaryQueryAttemptState.Settled)
            || verification is not null && (generation.Length != 2 || generation[1].State != DictionaryQueryAttemptState.Settled
                || generation[1].RatePolicyVersion != DictionaryAiCoreQualityContract.LimitsVersion))
            throw new DictionaryAiProviderException("work_not_owned");
        var context = JsonNode.Parse(job.ContextJson!)!.AsObject();
        var existing = context["qualityGate"] as JsonObject;
        if (verification is null && existing is not null
            || verification is not null && (existing is null || existing["state"]?.GetValue<string>() != "prepared"
                || !SameJson(existing["candidate"]!.ToJsonString(), DictionaryAiCoreQualityContract.Payload(candidate))))
            throw new DictionaryAiProviderException("context_changed");
        var evidence = new JsonObject
        {
            ["schemaVersion"] = QualityEvidenceSchema,
            ["workItemId"] = work.Permit.WorkItemId.ToString(),
            ["parentSchemaVersion"] = work.Scope.SchemaVersion,
            ["wireSchemaVersion"] = DictionaryAiCoreQualityContract.SchemaVersion,
            ["promptVersion"] = DictionaryAiCoreQualityContract.PromptVersion,
            ["limitsVersion"] = DictionaryAiCoreQualityContract.LimitsVersion,
            ["state"] = verification is null ? "prepared" : DictionaryAiCoreQualityContract.Passed(verification) ? "passed" : "review",
            ["candidate"] = JsonSerializer.SerializeToNode(candidate, candidate.GetType(), Json),
            ["verification"] = verification is null ? null : JsonSerializer.SerializeToNode(verification, Json),
            ["updatedAtUtc"] = clock.UtcNow
        };
        if (Encoding.UTF8.GetByteCount(evidence.ToJsonString(Json)) > DictionaryAiCoreQualityContract.MaximumEvidenceBytes)
            throw new DictionaryAiProviderException("context_limit");
        context["qualityGate"] = evidence;
        var stored = context.ToJsonString(Json);
        if (Encoding.UTF8.GetByteCount(stored) > 262144 || !await QueryStorageFitsAsync(db, stored, token))
            throw new DictionaryAiProviderException("context_limit");
        var changed = await db.DictionaryQueryJobs.Where(item => item.Id == job.Id && item.WorkItemId == work.Permit.WorkItemId
            && item.State == DictionaryQueryJobState.InProgress && item.ContextJson == job.ContextJson)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.ContextJson, stored), token);
        if (changed != 1) throw new DictionaryAiProviderException("context_changed");
        await tx.CommitAsync(token);
    }

    private static bool QualityPrepared(DictionaryQueryJob job)
    {
        using var context = JsonDocument.Parse(job.ContextJson!);
        return context.RootElement.TryGetProperty("qualityGate", out var value)
            && value.GetProperty("schemaVersion").GetString() == QualityEvidenceSchema
            && value.GetProperty("workItemId").GetString() == job.WorkItemId?.ToString()
            && value.GetProperty("state").GetString() == "prepared";
    }

    private static void RequireRecordedCoreQuality(DictionaryAiStageWork work, object candidate, DictionaryQueryJob job)
    {
        DictionaryAiCoreQualityContract.RequireApproval(work, candidate);
        if (!DictionaryAiCoreQualityContract.Required(candidate)) return;
        using var context = JsonDocument.Parse(job.ContextJson!);
        if (!context.RootElement.TryGetProperty("qualityGate", out var evidence)
            || evidence.GetProperty("schemaVersion").GetString() != QualityEvidenceSchema
            || evidence.GetProperty("state").GetString() != "passed"
            || evidence.GetProperty("workItemId").GetString() != work.Permit.WorkItemId.ToString()
            || evidence.GetProperty("parentSchemaVersion").GetString() != work.Scope.SchemaVersion
            || evidence.GetProperty("wireSchemaVersion").GetString() != DictionaryAiCoreQualityContract.SchemaVersion
            || evidence.GetProperty("promptVersion").GetString() != DictionaryAiCoreQualityContract.PromptVersion
            || evidence.GetProperty("limitsVersion").GetString() != DictionaryAiCoreQualityContract.LimitsVersion
            || !SameJson(evidence.GetProperty("candidate").GetRawText(), DictionaryAiCoreQualityContract.Payload(candidate)))
            throw new DictionaryAiProviderException("no_supported_result");
        DictionaryAiCoreQualityContract.RequireRecordedApproval(work, candidate,
            evidence.GetProperty("verification").GetRawText());
    }
}

