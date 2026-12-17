using System.Text.Json;
using System.Text.Json.Serialization;

namespace LexiLoop.Research.Evaluation;

public static class BenchmarkProtocol
{
    public const string Version = "lexiloop-comparative-benchmark-v1";
    public const string Boundary = "application_services";
    public static readonly string[] Arms = ["db_only", "direct_llm", "hybrid"];
    public static readonly string[] Categories = ["lemma", "pos", "translation", "definition", "form"];
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    public static string Normalize(string value) => value.Normalize(System.Text.NormalizationForm.FormC)
        .Trim().ToLowerInvariant();
}

public sealed record BenchmarkTranslation(string Text, string? Definition = null);
public sealed record BenchmarkSense(string? SourceDefinition, IReadOnlyList<BenchmarkTranslation> Translations);
public sealed record BenchmarkForm(string Text, string Type, string? Mood = null, string? Tense = null,
    string? Person = null, string? Number = null);
public sealed record BenchmarkOwner(string Lemma, string Variant, string PartOfSpeech,
    IReadOnlyList<BenchmarkSense> Senses, IReadOnlyList<BenchmarkForm> Forms);
public sealed record BenchmarkAnswer(IReadOnlyList<BenchmarkOwner> Owners)
{
    public static BenchmarkAnswer Empty { get; } = new([]);
}

public sealed record BenchmarkReferenceFact(string Id, string Category, string Key,
    IReadOnlyList<string> AllowedValues, IReadOnlyList<string> EvidenceIds, bool Required = true);
public sealed record BenchmarkEvidence(string Id, string Source, string Locator);
public sealed record BenchmarkCase(string Id, string Query, string QueryLanguage, string SnapshotId,
    IReadOnlyList<BenchmarkReferenceFact> Expected, bool ExpectedEmpty = false);
public sealed record BenchmarkSnapshot(string Id, BenchmarkAnswer InitialData);
public sealed record BenchmarkPlan(string Version, string Id, string ReferenceStatus,
    IReadOnlyList<BenchmarkEvidence> Evidence, IReadOnlyList<BenchmarkCase> Cases,
    IReadOnlyList<BenchmarkSnapshot> Snapshots, IReadOnlyList<string> Arms,
    IReadOnlyList<string> Scenarios, int Repetitions = 3, int RepeatedRequests = 3,
    int ConcurrentClients = 3, int RequestTimeoutSeconds = 180, bool RotateArmOrder = true);

public sealed record BenchmarkFact(string Category, string Key, string Value);
public sealed record BenchmarkQuality(int Correct, int Incorrect, int Required, int Covered,
    int Missing, int Unscored, decimal? Precision, decimal? Coverage, bool ExactMatch)
{
    public IReadOnlyDictionary<string, BenchmarkCategoryScore> Categories { get; init; } = new Dictionary<string, BenchmarkCategoryScore>();
}
public sealed record BenchmarkCategoryScore(int Correct, int Incorrect, int Required, int Covered, int Missing, decimal? Precision, decimal? Coverage);
public sealed record BenchmarkHttpFailure(int Status, string? ErrorCode = null, string? ErrorType = null);
public sealed record BenchmarkCall(Guid Id, string Kind, string Model, string State,
    decimal DurationMs, int? InputTokens, int? OutputTokens, int? ReasoningTokens,
    decimal ReservedUsd, decimal? ActualUsd, int? CountedInputTokens = null,
    string? Stage = null, string? Schema = null, string? Role = null, Guid? JobId = null, Guid? CountCallId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LexiLoop.Application.Dictionary.Ai.DictionaryAiCacheUsage? CacheUsage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BenchmarkHttpFailure? HttpFailure { get; init; }
}
public sealed record BenchmarkObservation(string Status, BenchmarkAnswer Answer, bool? CacheHit = null,
    decimal? FirstUsableMs = null, string? Failure = null);
public sealed record BenchmarkState(string Id, string SnapshotId, string Storage,
    IReadOnlyList<string> Migrations, BenchmarkAnswer InitialData);
public sealed record BenchmarkSample(int Occurrence, string Status, decimal LatencyMs,
    decimal? FirstUsableMs, bool? CacheHit, BenchmarkAnswer Answer, BenchmarkQuality? Quality,
    string? Failure);
public sealed record BenchmarkTrial(int Order, string Arm, string Scenario, int Repetition,
    string CaseId, string Query, string QueryLanguage, BenchmarkState? State,
    IReadOnlyList<BenchmarkSample> Samples, IReadOnlyList<BenchmarkCall> Calls, string? Failure);
public sealed record BenchmarkAggregate(string Arm, string Scenario, int Requests, int Successful,
    int Failed, int Cancelled, decimal? MeanMs, decimal? P50Ms, decimal? P95Ms,
    int PhysicalCalls, int CountCalls, int GenerationCalls, int UnknownCalls,
    int? InputTokens, int? OutputTokens, int? ReasoningTokens, decimal? ActualUsd,
    decimal UnknownReservedUsd, decimal? Precision, decimal? Coverage, decimal? CacheHitRate);
public sealed record BenchmarkRun(string Version, Guid RunId, string PlanId, string Mode,
    string ReferenceStatus, string MeasurementBoundary, DateTime StartedAtUtc, DateTime FinishedAtUtc,
    BenchmarkPlan Plan, IReadOnlyDictionary<string, string> Settings,
    IReadOnlyList<BenchmarkTrial> Trials, IReadOnlyList<BenchmarkAggregate> Aggregates,
    bool Cancelled, string? Failure);

public interface IBenchmarkTrial : IAsyncDisposable
{
    BenchmarkState State { get; }
    Task<BenchmarkObservation> ExecuteAsync(BenchmarkCase test, CancellationToken token);
    Task<IReadOnlyList<BenchmarkCall>> CallsAsync(CancellationToken token);
}

public interface IBenchmarkTrialFactory : IAsyncDisposable
{
    string Mode { get; }
    IReadOnlyDictionary<string, string> Settings { get; }
    Task<IBenchmarkTrial> CreateAsync(string arm, BenchmarkSnapshot snapshot, string trialId,
        CancellationToken token);
}

public sealed class BenchmarkException(string code) : Exception(code)
{
    public string Code { get; } = code;
    public BenchmarkHttpFailure? HttpFailure { get; init; }
}
