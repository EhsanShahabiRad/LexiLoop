using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.PairedTranslationVerification;

public sealed record PairedCandidate(string CandidateId, string OriginalText);
public sealed record PairedObservation(TranslationOnlyIdentity Identity, double GenerationStageMs, decimal GenerationKnownUsd, int GenerationInputTokens, int GenerationOutputTokens, IReadOnlyList<PairedCandidate> Candidates);
public sealed record PairedSelection(string Version, string Id, string InputRunRelativePath, double FixedDatabaseMs, IReadOnlyList<PairedObservation> Observations);
public sealed record PairedApproval(Guid Id, string PlanId, decimal MaximumUsd, DateTime ActivatedAtUtc, DateTime ExpiresAtUtc, bool AllowPaidVerifier, int MaximumVerifierOperations, bool AllowNewTranslations, bool AllowDatabase)
{
    public void Validate(DateTime now)
    {
        if (Id == Guid.Empty || PlanId != "test04b-paired-verifier" || !AllowPaidVerifier || AllowNewTranslations || AllowDatabase || MaximumVerifierOperations != 80
            || MaximumUsd is <= 0 or > 5 || ActivatedAtUtc.Kind != DateTimeKind.Utc || ExpiresAtUtc.Kind != DateTimeKind.Utc
            || ActivatedAtUtc > now || ExpiresAtUtc <= now || ExpiresAtUtc > ActivatedAtUtc.AddHours(4))
            throw new BenchmarkException("invalid_paired_approval");
    }
}
public sealed record CandidateDecision(string CandidateId, string Verdict);
public sealed record DecisionOutput(bool StructuralValid, string? Failure, string OriginalPayload, IReadOnlyList<CandidateDecision> Decisions, IReadOnlyList<string> OriginalDecisionJson)
{
    public static DecisionOutput Parse(IReadOnlyList<PairedCandidate> candidates, string payload)
    {
        var decisions = new List<CandidateDecision>(); var raw = new List<string>(); string? failure = null;
        try
        {
            if (Encoding.UTF8.GetByteCount(payload) > 65536) throw new BenchmarkException("decision_payload_size_limit");
            using var doc = JsonDocument.Parse(payload, new() { MaxDepth = 8 }); var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 1 || !root.TryGetProperty("decisions", out var array) || array.ValueKind != JsonValueKind.Array)
                throw new BenchmarkException("decisions_object_required");
            var expected = candidates.Select(c => c.CandidateId).ToHashSet(StringComparer.Ordinal);
            if (expected.Count != candidates.Count || expected.Count == 0) throw new BenchmarkException("invalid_candidate_input");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in array.EnumerateArray())
            {
                raw.Add(e.GetRawText());
                if (e.ValueKind != JsonValueKind.Object || e.EnumerateObject().Count() != 2 || !e.TryGetProperty("candidateId", out var id) || !e.TryGetProperty("verdict", out var verdict)
                    || id.ValueKind != JsonValueKind.String || verdict.ValueKind != JsonValueKind.String) { failure ??= "invalid_decision_fields"; continue; }
                var text = id.GetString()!; var value = verdict.GetString()!; decisions.Add(new(text, value));
                if (!expected.Contains(text)) failure ??= "unknown_candidate_id";
                if (!seen.Add(text)) failure ??= "duplicate_candidate_decision";
                if (value is not ("pass" or "review" or "reject")) failure ??= "invalid_decision_verdict";
            }
            if (array.GetArrayLength() != candidates.Count || !seen.SetEquals(expected)) failure ??= "missing_candidate_decisions";
        }
        catch (JsonException) { failure = "malformed_decision_json"; }
        catch (BenchmarkException e) { failure = e.Code; }
        return new(failure is null, failure, payload, decisions, raw);
    }
    public IReadOnlyList<PairedCandidate> Retained(IReadOnlyList<PairedCandidate> original)
    {
        if (!StructuralValid) return [];
        var passed = Decisions.Where(d => d.Verdict == "pass").Select(d => d.CandidateId).ToHashSet(StringComparer.Ordinal);
        return original.Where(c => passed.Contains(c.CandidateId)).ToArray();
    }
}
public static class PairedContract
{
    public static JsonObject Request(PairedObservation observation, BenchmarkModelProfile profile, string prompt, JsonElement schema)
    {
        profile.Validate(); if (profile.SendPromptCacheOptions) throw new BenchmarkException("explicit_prefix_cache_forbidden");
        var input = new JsonObject { ["canonicalInfinitive"] = observation.Identity.CanonicalInfinitive,
            ["candidates"] = new JsonArray(observation.Candidates.Select(c => (JsonNode)new JsonObject { ["candidateId"] = c.CandidateId, ["originalText"] = c.OriginalText }).ToArray()) };
        return new JsonObject { ["model"] = profile.Model, ["instructions"] = prompt, ["input"] = input.ToJsonString(),
            ["reasoning"] = new JsonObject { ["effort"] = profile.ReasoningEffort },
            ["text"] = new JsonObject { ["format"] = new JsonObject { ["type"] = "json_schema", ["name"] = "lexiloop_test04b_paired_v1", ["strict"] = true, ["schema"] = JsonNode.Parse(schema.GetRawText()) } } };
    }
}
public sealed record PairedSample(PairedObservation Original, string Status, double? VerificationStageMs, double? BindingValidationMs, double DatabaseRetrievalMs, double WithoutVerifierMs, double? WithVerifierMs, DecisionOutput? Output, IReadOnlyList<PairedCandidate> VerifiedTranslations, IReadOnlyList<TranslationAttempt> Attempts, string? Failure);
