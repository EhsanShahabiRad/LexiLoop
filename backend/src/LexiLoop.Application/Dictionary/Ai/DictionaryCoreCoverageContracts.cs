namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryCoreCoveragePolicy(bool Enabled = false, int ReviewIntervalMonths = 6, string ProtocolVersion = "v1");

public sealed record DictionaryCoreCoverageRequest(
    string QueryText, string QueryLanguage, string LearningLanguage, string ReferenceLanguage,
    string CompletenessProfileVersion, DictionaryAiEnrichmentContext ExistingData)
{
    public string SchemaVersion => DictionaryCoreCoverageContract.SchemaVersion;
    public string Stage => "sense_inventory";
}

public sealed record DictionaryCoreCoverageResult(
    string SchemaVersion, string Stage, string Status, DictionaryCoreCoverageData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode);

public sealed record DictionaryCoreCoverageData(
    string AssessmentStatus, IReadOnlyList<string> AcceptedSenseRefs,
    IReadOnlyList<DictionaryCoreCoverageSense> NewSenses,
    IReadOnlyList<string> AcceptedTranslationRefs, IReadOnlyList<DictionaryAiNewTranslation> NewTranslations);

public sealed record DictionaryCoreCoverageSense(string Reference, DictionaryAiNewSense Sense);

public interface IDictionaryCoreCoverageProvider
{
    Task<DictionaryCoreCoverageResult> AssessAsync(
        DictionaryCoreCoverageRequest request, CancellationToken cancellationToken = default);
}

public interface IDictionaryCoreCoverageScheduler
{
    Task ScheduleAsync(DictionaryResolutionRequest request,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken cancellationToken);
}

public interface IDictionaryCoreCoverageProcessor
{
    Task<bool> ProcessNextAsync(CancellationToken cancellationToken);
}

public interface IDictionaryCoreCoverageStore
{
    Task EnqueueAsync(IReadOnlyList<Guid> lexemeIds, CancellationToken cancellationToken);
    Task<DictionaryAiStageWork?> AcquireNextAsync(DateTime deadlineUtc, CancellationToken cancellationToken);
    Task CommitCoverageAsync(DictionaryAiStageWork work, DictionaryCoreCoverageResult result,
        int reviewIntervalMonths, CancellationToken cancellationToken);
}
