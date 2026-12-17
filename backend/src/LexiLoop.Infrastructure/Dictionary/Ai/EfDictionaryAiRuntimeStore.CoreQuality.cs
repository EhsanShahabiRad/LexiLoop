using System.Data;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryAiCoreQualityJournal
{
    private const string QualityEvidenceSchema = "lexiloop-core-quality-evidence-v1";
    private const string CompactQualityEvidenceSchema = "lexiloop-core-quality-evidence-v2";

    private const string ReferenceQualityEvidenceSchema = "lexiloop-core-quality-evidence-v3";

    private static string EvidencePrompt(bool ownerMapping, string parent) => ownerMapping
        ? DictionaryAiCoreQualityContract.OwnerMappingPromptVersion : DictionaryAiCoreQualityContract.PromptFor(parent);

    private static string EvidenceSchema(string parent) => DictionaryLazyContract.IsReferenceDefinition(parent)
        ? ReferenceQualityEvidenceSchema : parent == DictionaryLazyContract.CoreSchema
        ? CompactQualityEvidenceSchema : QualityEvidenceSchema;

    private static string WithoutCoreQuality(string context)
    {
        var value = JsonNode.Parse(context)!.AsObject();
        if (value["qualityGate"] is { } quality)
        {
            string[] fields = ["schemaVersion", "workItemId", "parentSchemaVersion", "wireSchemaVersion",
                "promptVersion", "limitsVersion", "state", "candidate", "verification", "updatedAtUtc"];
            if (quality is not JsonObject evidence || evidence.Count != fields.Length
                || evidence.Any(item => !fields.Contains(item.Key))
                || evidence["schemaVersion"]?.GetValue<string>() != EvidenceSchema(evidence["parentSchemaVersion"]?.GetValue<string>() ?? "")
                || evidence["schemaVersion"]?.GetValue<string>() == CompactQualityEvidenceSchema
                    && evidence["parentSchemaVersion"]?.GetValue<string>() != DictionaryLazyContract.CoreSchema
                || evidence["wireSchemaVersion"]?.GetValue<string>() != DictionaryAiCoreQualityContract.WireFor(evidence["parentSchemaVersion"]?.GetValue<string>() ?? "")
                || evidence["promptVersion"]?.GetValue<string>() != EvidencePrompt(value["resolutionPolicy"]?.GetValue<string>() == DictionaryLazyContract.ResolutionPolicy, evidence["parentSchemaVersion"]?.GetValue<string>() ?? "")
                || evidence["limitsVersion"]?.GetValue<string>() != DictionaryAiCoreQualityContract.LimitsFor(evidence["parentSchemaVersion"]?.GetValue<string>() ?? "")
                || evidence["parentSchemaVersion"]?.GetValue<string>() != value["request"]?["schemaVersion"]?.GetValue<string>()
                || evidence["state"]?.GetValue<string>() is not ("prepared" or "passed" or "review" or "partial")
                || evidence["state"]?.GetValue<string>() == "partial"
                    && evidence["schemaVersion"]?.GetValue<string>() is not (CompactQualityEvidenceSchema or ReferenceQualityEvidenceSchema)
                    && value["resolutionPolicy"]?.GetValue<string>() != DictionaryLazyContract.ResolutionPolicy
                || evidence["candidate"] is not JsonObject
                || Encoding.UTF8.GetByteCount(evidence.ToJsonString(Json)) > DictionaryAiCoreQualityContract.MaximumEvidenceBytes)
                throw new DictionaryAiProviderException("context_changed");
        }
        value.Remove("qualityGate");
        return WithoutTokenBilling(value.ToJsonString(Json));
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
                || generation[1].RatePolicyVersion != DictionaryAiCoreQualityContract.LimitsFor(work.Scope.SchemaVersion)))
            throw new DictionaryAiProviderException("work_not_owned");
        var context = JsonNode.Parse(job.ContextJson!)!.AsObject();
        var existing = context["qualityGate"] as JsonObject;
        if (verification is null && existing is not null
            || verification is not null && (existing is null || existing["state"]?.GetValue<string>() != "prepared"
                || !SameJson(existing["candidate"]!.ToJsonString(), DictionaryAiCoreQualityContract.Payload(candidate))))
            throw new DictionaryAiProviderException("context_changed");
        var evidence = new JsonObject
        {
            ["schemaVersion"] = EvidenceSchema(work.Scope.SchemaVersion),
            ["workItemId"] = work.Permit.WorkItemId.ToString(),
            ["parentSchemaVersion"] = work.Scope.SchemaVersion,
            ["wireSchemaVersion"] = DictionaryAiCoreQualityContract.WireFor(work.Scope.SchemaVersion),
            ["promptVersion"] = EvidencePrompt(work.Request is DictionaryVerbOwnerResolutionRequest, work.Scope.SchemaVersion),
            ["limitsVersion"] = DictionaryAiCoreQualityContract.LimitsFor(work.Scope.SchemaVersion),
            ["state"] = verification is null ? "prepared" : DictionaryAiCoreQualityContract.AcceptanceState(work, candidate, verification),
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
            && value.GetProperty("schemaVersion").GetString() == EvidenceSchema(job.SchemaVersion)
            && value.GetProperty("workItemId").GetString() == job.WorkItemId?.ToString()
            && value.GetProperty("state").GetString() == "prepared";
    }

    private static void RequireRecordedCoreQuality(DictionaryAiStageWork work, object candidate, DictionaryQueryJob job)
    {
        DictionaryAiCoreQualityContract.RequireApproval(work, candidate);
        if (!DictionaryAiCoreQualityContract.Required(work,candidate)) return;
        using var context = JsonDocument.Parse(job.ContextJson!);
        if (!context.RootElement.TryGetProperty("qualityGate", out var evidence)
            || evidence.GetProperty("schemaVersion").GetString() != EvidenceSchema(work.Scope.SchemaVersion)
            || evidence.GetProperty("state").GetString() is not ("passed" or "partial")
            || evidence.GetProperty("state").GetString() == "partial" && candidate is not (DictionaryVerbCoreResult or DictionaryVerbCoreV2Result or DictionarySenseDetailsV2Result)
                && work.Request is not DictionaryVerbOwnerResolutionRequest
            || evidence.GetProperty("workItemId").GetString() != work.Permit.WorkItemId.ToString()
            || evidence.GetProperty("parentSchemaVersion").GetString() != work.Scope.SchemaVersion
            || evidence.GetProperty("wireSchemaVersion").GetString() != DictionaryAiCoreQualityContract.WireFor(work.Scope.SchemaVersion)
            || evidence.GetProperty("promptVersion").GetString() != EvidencePrompt(work.Request is DictionaryVerbOwnerResolutionRequest, work.Scope.SchemaVersion)
            || evidence.GetProperty("limitsVersion").GetString() != DictionaryAiCoreQualityContract.LimitsFor(work.Scope.SchemaVersion)
            || !SameJson(evidence.GetProperty("candidate").GetRawText(), DictionaryAiCoreQualityContract.Payload(candidate)))
            throw new DictionaryAiProviderException("no_supported_result");
        DictionaryAiCoreQualityContract.RequireRecordedApproval(work, candidate,
            evidence.GetProperty("verification").GetRawText());
        if (DictionaryLazyContract.IsReferenceDefinition(work.Scope.SchemaVersion))
        {
            var verification = new DictionaryAiCoreQualityContract().ReadResponse(DictionaryAiCoreQualityContract.Create(work,candidate),evidence.GetProperty("verification").GetRawText());
            if(evidence.GetProperty("state").GetString()!=DictionaryAiCoreQualityContract.AcceptanceState(work,candidate,verification))
                throw new DictionaryAiProviderException("context_changed");
        }
        if (candidate is DictionaryVerbCoreResult compact)
        {
            var accepted = DictionaryAiCoreQualityContract.ApprovedCompactCore(work, compact);
            var expected = accepted.Data!.Candidates.Sum(c => c.Senses.Count) == compact.Data!.Candidates.Sum(c => c.Senses.Count)
                ? "passed" : "partial";
            if (evidence.GetProperty("state").GetString() != expected)
                throw new DictionaryAiProviderException("context_changed");
        }
    }

    private static Task<bool> HasPartialCoreQualityAsync(LexiLoopDbContext db, Guid rootId, CancellationToken token) =>
        db.DictionaryQueryJobs.AnyAsync(job => job.OperationId == rootId && (job.SchemaVersion == DictionaryLazyContract.ResolutionSchema || job.SchemaVersion == DictionaryLazyContract.CoreSchema || job.SchemaVersion == DictionaryLazyContract.CoreV2Schema || job.SchemaVersion == DictionaryLazyContract.CoreV3Schema)
            && job.State == DictionaryQueryJobState.Completed && job.ContextJson != null
            && (EF.Functions.JsonContains(job.ContextJson,
                "{\"qualityGate\":{\"schemaVersion\":\"lexiloop-core-quality-evidence-v2\",\"state\":\"partial\",\"parentSchemaVersion\":\"lexiloop-ai-verb-core-v1\"}}")
                || EF.Functions.JsonContains(job.ContextJson,"{\"resolutionPolicy\":\"verb-owner-mapping-v2\",\"qualityGate\":{\"state\":\"partial\",\"parentSchemaVersion\":\"lexiloop-ai-verb-resolution-v1\"}}")
                || EF.Functions.JsonContains(job.ContextJson,"{\"qualityGate\":{\"schemaVersion\":\"lexiloop-core-quality-evidence-v3\",\"state\":\"partial\",\"parentSchemaVersion\":\"lexiloop-ai-verb-core-v2\"}}" ) || EF.Functions.JsonContains(job.ContextJson,"{\"qualityGate\":{\"schemaVersion\":\"lexiloop-core-quality-evidence-v3\",\"state\":\"partial\",\"parentSchemaVersion\":\"lexiloop-ai-verb-core-v3\"}}")), token);
}

