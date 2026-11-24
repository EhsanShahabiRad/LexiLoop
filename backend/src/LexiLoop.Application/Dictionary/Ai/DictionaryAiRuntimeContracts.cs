namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiRuntimePolicy(bool Enabled = false);

public sealed record DictionaryAiStageWork(
    DictionaryAiWorkScope Scope,
    DictionaryAiWorkPermit Permit,
    object Request,
    Guid? LexemeId);

public interface IDictionaryAiRuntimeStore : IDictionaryAiWorkAuthorizer
{
    Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken);
    Task<DictionaryAiStageWork?> AcquireAsync(
        DictionaryResolutionRequest request, DictionaryAiQueryResolutionCandidate? candidate,
        string stage, DateTime deadlineUtc, CancellationToken cancellationToken);
    Task CommitAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken);
    Task FinishAsync(DictionaryAiStageWork work, string? failureCode, CancellationToken cancellationToken);
}

public interface IDictionaryAiResolutionFallback
{
    Task<DictionaryResolutionResultDto> ResolveAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken);
}

public interface IDictionaryAiEnrichmentService
{
    Task EnrichAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken = default);
}

public interface IDictionaryAiWorkAttemptRecorder
{
    Task RecordAttemptAsync(DictionaryAiWorkScope scope, DictionaryAiWorkPermit permit,
        CancellationToken cancellationToken);
}
