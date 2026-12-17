using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Research.Evaluation;

public sealed record TranslationOnlyIdentity(int Order, string Id, string VerbId, string OriginalQuery,
    string QueryType, int Repetition, string CanonicalInfinitive);
public sealed record TranslationOnlyPlan(string Version, string Id, IReadOnlyList<TranslationOnlyIdentity> Observations)
{
    public void Validate(JsonElement reference)
    {
        var verbs = reference.GetProperty("verbs").EnumerateArray().ToArray();
        if (Version != "lexiloop-translation-only-v1" || Id != "test04a-without-verifier"
            || verbs.Length != 20 || Observations.Count != 80) throw new BenchmarkException("invalid_translation_plan");
        var expected = new List<TranslationOnlyIdentity>();
        for (var repetition = 1; repetition <= 2; repetition++)
            foreach (var verb in verbs)
                foreach (var kind in new[] { "lemma", "form" })
                {
                    var order = expected.Count + 1;
                    expected.Add(new(order, $"T04A-{order:000}", verb.GetProperty("id").GetString()!,
                        verb.GetProperty(kind == "lemma" ? "submittedLemmaQuery" : "form").GetString()!,
                        kind, repetition, verb.GetProperty("canonicalLemma").GetString()!));
                }
        if (!expected.SequenceEqual(Observations)) throw new BenchmarkException("frozen_query_mapping_mismatch");
    }
}
public sealed record TranslationOnlyProfiles(BenchmarkModelProfile Producer, BenchmarkModelProfile Verifier);
public sealed record TranslationOnlyApproval(Guid Id, string PlanId, decimal MaximumUsd,
    DateTime ExpiresAtUtc, bool AllowPaidProvider)
{
    public void Validate(DateTime now)
    {
        if (Id == Guid.Empty || PlanId != "test04a-without-verifier" || !AllowPaidProvider
            || MaximumUsd is <= 0 or > 5 || ExpiresAtUtc.Kind != DateTimeKind.Utc
            || ExpiresAtUtc <= now || ExpiresAtUtc > now.AddHours(4))
            throw new BenchmarkException("invalid_translation_approval");
    }
}
public sealed record TranslationCandidate(string Id, int Index, string OriginalJson,
    string? OriginalText, string? NormalizedText);
public sealed record TranslationTransform(int Index, string Before, string After, string Operation);
public sealed record TranslationList(bool StructuralValid, string? Failure, string OriginalPayload,
    IReadOnlyList<TranslationCandidate> Candidates, IReadOnlyList<TranslationTransform> Transformations,
    IReadOnlyList<int> ExactDuplicateIndices, IReadOnlyList<int> NormalizedDuplicateIndices)
{
    public static TranslationList Parse(string observationId, string payload)
    {
        var candidates = new List<TranslationCandidate>(); var transforms = new List<TranslationTransform>();
        var duplicates = new List<int>(); var normalizedDuplicates = new List<int>();
        string? failure = null;
        try
        {
            if (Encoding.UTF8.GetByteCount(payload) > 65536) throw new BenchmarkException("translation_size_limit");
            using var json = JsonDocument.Parse(payload, new() { MaxDepth = 8 });
            if (json.RootElement.ValueKind != JsonValueKind.Array) throw new BenchmarkException("translation_array_required");
            if (json.RootElement.GetArrayLength() > 1024) throw new BenchmarkException("translation_count_limit");
            var exact = new HashSet<string>(StringComparer.Ordinal); var normalized = new HashSet<string>(StringComparer.Ordinal);
            foreach (var element in json.RootElement.EnumerateArray())
            {
                var index = candidates.Count + 1;
                var original = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
                var text = original?.Normalize(NormalizationForm.FormC).Trim();
                candidates.Add(new($"{observationId}:C{index:0000}", index, element.GetRawText(), original, text));
                if (original is null) { failure ??= "translation_string_required"; continue; }
                if (text!.Length == 0) failure ??= "empty_translation";
                if (original.Length > 1024) failure ??= "translation_string_size_limit";
                if (text != original) transforms.Add(new(index, original, text, "unicode_nfc_then_trim"));
                if (!exact.Add(original)) duplicates.Add(index);
                if (!normalized.Add(text)) normalizedDuplicates.Add(index);
            }
            if (candidates.Count == 0) failure ??= "empty_translation_list";
            if (duplicates.Count > 0) failure ??= "exact_duplicate_translation";
        }
        catch (JsonException) { failure = "malformed_translation_json"; }
        catch (BenchmarkException e) { failure = e.Code; }
        return new(failure is null, failure, payload, candidates, transforms, duplicates, normalizedDuplicates);
    }
}
public static class TranslationOnlyContract
{
    public const string Prompt = "Return the English translations of the German verb supplied as the sole input.\n"
        + "Include common and established secondary translations of this verb.\n"
        + "Return only a JSON array containing English translation strings.\n"
        + "Do not generate definitions, examples, grammar, morphology, conjugations, pronunciation, semantic categories, usage notes, explanations, or additional metadata.\n"
        + "Do not invent unsupported meanings. Do not repeat identical translation strings.";
    public const string VerifierPrompt = "Verify the English translation candidates for the supplied German canonical infinitive. "
        + "Return exactly one decision for each supplied candidateId: pass for an established translation supported for the bare verb, "
        + "review for a context-dependent, construction-restricted, ambiguous or uncertain translation, or reject for an unsupported or incorrect translation. "
        + "Do not add, rewrite, normalize, combine or regenerate translations. Do not infer missing context. "
        + "Return only the requested decisions object with candidateId and verdict;preserve every candidate identity.";
    public static JsonObject Request(string infinitive, BenchmarkModelProfile profile)
    {
        if (string.IsNullOrWhiteSpace(infinitive) || infinitive.Length > 128 || infinitive.Any(char.IsControl))
            throw new BenchmarkException("invalid_canonical_infinitive");
        if (profile.SendPromptCacheOptions) throw new BenchmarkException("explicit_cache_options_forbidden");
        profile.Validate();
        var body = new JsonObject { ["model"] = profile.Model, ["instructions"] = Prompt,
            ["input"] = infinitive, ["text"] = new JsonObject { ["format"] = new JsonObject { ["type"] = "text" } } };
        if (profile.ReasoningEffort is not null) body["reasoning"] = new JsonObject { ["effort"] = profile.ReasoningEffort };
        return body;
    }
}

public sealed record TranslationAttempt(Guid Id, string ObservationId, string Kind, string Model, string State,
    double DurationMs, int? InputTokens, int? OutputTokens, int? ReasoningTokens, int? CachedInputTokens,
    int? CountedInputTokens, decimal ReservedUsd, decimal? ActualUsd, Guid? CountCallId = null, int? HttpStatus = null,
    bool Dispatched = true);
public sealed record TranslationOnlySample(TranslationOnlyIdentity Identity, string Status, double? GenerationStageMs,
    double? StructuralValidationMs, double DatabaseRetrievalMs, double? EstimatedCombinedMs,
    TranslationList? Output, IReadOnlyList<TranslationAttempt> Attempts, string? Failure);

public sealed class TranslationOnlyStore(string directory)
{
    public string DirectoryPath { get; } = Path.GetFullPath(directory);
    public double ArchivalMs { get; private set; }
    public async Task SaveAsync(string name, object value)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            await using var file = new FileStream(Path.Combine(DirectoryPath, name), FileMode.CreateNew,
                FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
            await JsonSerializer.SerializeAsync(file, value, BenchmarkProtocol.Json);
            await file.FlushAsync(); file.Flush(true);
        }
        finally { ArchivalMs += watch.Elapsed.TotalMilliseconds; }
    }
}
