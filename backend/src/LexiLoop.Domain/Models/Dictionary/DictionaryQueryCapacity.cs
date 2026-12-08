namespace LexiLoop.Domain.Models.Dictionary;

public static class DictionaryQueryCapacity
{
    public const string LimitsVersion = "lexiloop-ai-query-operation-limits-v3-r5";
    public const string PriorLifecycleLimitsVersion = "lexiloop-ai-query-operation-limits-v3-r4";
    public const string PriorOptionalLimitsVersion = "lexiloop-ai-query-operation-limits-v3-r3";
    public const int RootLifetimeSeconds = 4800;
    public const int FullCoreDeadlineSeconds = 2400;
    public const string PreviousLimitsVersion = "lexiloop-ai-query-operation-limits-v3-r2";
    public const int OptionalBundleSeconds = 2400;
    public const string LegacyLimitsVersion = "lexiloop-ai-query-operation-limits-v3";
    public const int MaximumPages = 16;
    public const int MaximumCandidates = 64;
    public const int CandidatesPerPage = 4;
    public const int MaximumRetainedJobs = 400;
    public const int MaximumRetainedAttempts = 1200;
}

