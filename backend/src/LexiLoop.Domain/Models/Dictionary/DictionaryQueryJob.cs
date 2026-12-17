using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryJob : BaseEntity
{
    public const int FocusedVerbExecutionSeconds = 180;
    private DictionaryQueryJob() { }

    public DictionaryQueryJob(Guid operationId, DictionaryQueryJobPurpose purpose, DictionaryAiStage stage,
        string schemaVersion, Guid? pageId, Guid? candidateId, Guid? wordLexemeId, DateTime nowUtc,
        Guid? wordSenseId = null, string requestKey = "owner")
    {
        OperationId = DomainGuard.RequireId(operationId, nameof(operationId));
        if (!Enum.IsDefined(purpose) || !Enum.IsDefined(stage)) throw new ArgumentOutOfRangeException(nameof(purpose));
        foreach (var value in new[] { pageId, candidateId, wordLexemeId, wordSenseId })
            if (value.HasValue) DomainGuard.RequireId(value.Value, nameof(value));
        var valid = purpose switch
        {
            DictionaryQueryJobPurpose.Discovery => pageId.HasValue && candidateId is null && wordLexemeId is null
                && stage == DictionaryAiStage.QueryResolution,
            DictionaryQueryJobPurpose.Core => pageId is null && candidateId.HasValue
                && stage is DictionaryAiStage.SenseInventory or DictionaryAiStage.TranslationCompletion
                && (stage != DictionaryAiStage.TranslationCompletion || wordLexemeId.HasValue),
            DictionaryQueryJobPurpose.Assessment => pageId is null && wordLexemeId.HasValue
                && stage == DictionaryAiStage.SenseInventory,
            DictionaryQueryJobPurpose.Optional => pageId is null && wordLexemeId.HasValue
                && stage is DictionaryAiStage.GrammarMorphology or DictionaryAiStage.LexicalRelations or DictionaryAiStage.Pronunciation,
            _ => false
        };
        if (!valid) throw new ArgumentException("The job purpose and owned stage must match.");
        ValidateFocus(purpose, stage, schemaVersion, wordSenseId, requestKey);
        WordSenseId = wordSenseId;
        RequestKey = requestKey;
        Purpose = purpose;
        Stage = stage;
        SchemaVersion = DictionaryQueryValue.Ascii(schemaVersion, 64);
        PageId = pageId;
        CandidateId = candidateId;
        WordLexemeId = wordLexemeId;
        State = DictionaryQueryJobState.Pending;
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        NotBeforeUtc = nowUtc;
    }

    public void Defer(DateTime notBeforeUtc)
    {
        DomainGuard.RequireUtc(notBeforeUtc, nameof(notBeforeUtc));
        if (State is not (DictionaryQueryJobState.Pending or DictionaryQueryJobState.WaitingExternal)
            || notBeforeUtc < CreatedAtUtc)
            throw new InvalidOperationException("Only pending intent can be deferred.");
        NotBeforeUtc = notBeforeUtc;
    }

    public void Acquire(Guid workItemId, string contextJson, DateTime nowUtc,
        DateTime rootExpiryUtc, DateTime? optionalDeadlineUtc = null)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        DomainGuard.RequireUtc(rootExpiryUtc, nameof(rootExpiryUtc));
        if (State is not (DictionaryQueryJobState.Pending or DictionaryQueryJobState.WaitingExternal)
            || nowUtc < NotBeforeUtc || nowUtc >= rootExpiryUtc)
            throw new InvalidOperationException("A schedulable live job is required.");
        var focusedSeconds = SchemaVersion is "lexiloop-ai-verb-resolution-v1" or "lexiloop-ai-verb-core-v3"
            or "lexiloop-ai-sense-details-v3" or "lexiloop-ai-verb-grammar-section-v1" or "lexiloop-ai-pronunciation-v1"
            ? FocusedVerbExecutionSeconds : 60;
        var maximum = Purpose == DictionaryQueryJobPurpose.Optional
            ? optionalDeadlineUtc ?? throw new ArgumentException("The root optional deadline is required.")
            : nowUtc.AddSeconds(Purpose == DictionaryQueryJobPurpose.Assessment ? 180 : focusedSeconds);
        if ((RequestKey != "owner" || Purpose == DictionaryQueryJobPurpose.Optional && SchemaVersion == "lexiloop-ai-pronunciation-v1")
            && maximum > nowUtc.AddSeconds(focusedSeconds)) maximum = nowUtc.AddSeconds(focusedSeconds);
        DomainGuard.RequireUtc(maximum, nameof(optionalDeadlineUtc));
        var deadline = maximum < rootExpiryUtc ? maximum : rootExpiryUtc;
        if (DeadlineAtUtc.HasValue) deadline = DeadlineAtUtc.Value;
        if (nowUtc >= deadline) throw new InvalidOperationException("The original job deadline expired.");
        WorkItemId = DomainGuard.RequireId(workItemId, nameof(workItemId));
        ContextJson = DictionaryQueryValue.JsonObject(contextJson, 262144);
        StartedAtUtc ??= nowUtc;
        DeadlineAtUtc = deadline;
        State = DictionaryQueryJobState.InProgress;
    }

    public void WaitForExternal()
    {
        if (State is not (DictionaryQueryJobState.Pending or DictionaryQueryJobState.WaitingExternal))
            throw new InvalidOperationException("A waiting job cannot own a work permit.");
        WorkItemId = null;
        State = DictionaryQueryJobState.WaitingExternal;
    }

    public void RecordDefinitionEvidence(string contextJson)
    {
        if (State != DictionaryQueryJobState.InProgress || SchemaVersion is not ("lexiloop-ai-verb-core-v2" or "lexiloop-ai-sense-details-v2" or "lexiloop-ai-verb-core-v3" or "lexiloop-ai-sense-details-v3"))
            throw new InvalidOperationException("Definition evidence requires a current versioned job.");
        ContextJson = DictionaryQueryValue.JsonObject(contextJson, 262144);
    }

    public void RecordTokenBillingEvidence(string contextJson)
    {
        if (State != DictionaryQueryJobState.InProgress || WorkItemId is null || ContextJson is null)
            throw new InvalidOperationException("Billing evidence requires an owned in-progress job.");
        ContextJson = DictionaryQueryValue.JsonObject(contextJson, 262144);
    }

    public void Finish(DateTime nowUtc, string? reason = null, bool cancelled = false)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (nowUtc < (StartedAtUtc ?? CreatedAtUtc)
            || State is DictionaryQueryJobState.Completed or DictionaryQueryJobState.Failed or DictionaryQueryJobState.Cancelled)
            throw new InvalidOperationException("A current unfinished job is required.");
        LastFailureCode = DictionaryQueryValue.Reason(reason);
        State = cancelled ? DictionaryQueryJobState.Cancelled
            : reason is null ? DictionaryQueryJobState.Completed : DictionaryQueryJobState.Failed;
        CompletedAtUtc = nowUtc;
    }

    private static void ValidateFocus(DictionaryQueryJobPurpose purpose, DictionaryAiStage stage,
        string schema, Guid? sense, string key)
    {
        if (key == "owner" && sense is null) return;
        var valid = purpose == DictionaryQueryJobPurpose.Optional && key.Length <= 128 &&
            (stage == DictionaryAiStage.LexicalRelations && schema is "lexiloop-ai-sense-details-v1" or "lexiloop-ai-sense-details-v2" or "lexiloop-ai-sense-details-v3"
                && sense.HasValue && key == "details"
            || stage == DictionaryAiStage.GrammarMorphology && schema == "lexiloop-ai-verb-grammar-section-v1"
                && (sense.HasValue ? key == "sense_valency" : key is "classification" or "principal_parts"
                    || System.Text.RegularExpressions.Regex.IsMatch(key, "\\Aactive_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+\\z")));
        if (!valid) throw new ArgumentException("A supported exact component selector is required.");
    }

    public Guid OperationId { get; private set; }
    public Guid? PageId { get; private set; }
    public Guid? CandidateId { get; private set; }
    public Guid? WordLexemeId { get; private set; }
    public Guid? WordSenseId { get; private set; }
    public string RequestKey { get; private set; } = "owner";
    public DictionaryQueryJobPurpose Purpose { get; private set; }
    public DictionaryAiStage Stage { get; private set; }
    public string SchemaVersion { get; private set; } = string.Empty;
    public DictionaryQueryJobState State { get; private set; }
    public Guid? WorkItemId { get; private set; }
    public string? ContextJson { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime NotBeforeUtc { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? DeadlineAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? LastFailureCode { get; private set; }
}
