using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryAttempt : BaseEntity
{
    private DictionaryQueryAttempt() { }

    public DictionaryQueryAttempt(Guid operationId, Guid jobId, DictionaryQueryRequestKind kind,
        int attemptNumber, Guid? countAttemptId, int? countedInputTokens, int reservedOutputTokens,
        decimal reservedUsd, string modelCode, string ratePolicyVersion, DateTime nowUtc)
    {
        OperationId = DomainGuard.RequireId(operationId, nameof(operationId));
        JobId = DomainGuard.RequireId(jobId, nameof(jobId));
        if (!Enum.IsDefined(kind) || reservedUsd < 0) throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind == DictionaryQueryRequestKind.InputCount)
        {
            if (attemptNumber is < 1 or > 2 || countAttemptId.HasValue || countedInputTokens.HasValue
                || reservedOutputTokens != 0 || reservedUsd != 0)
                throw new ArgumentException("Counting has no generation reservation.");
        }
        else if (attemptNumber is < 1 or > 2 || countAttemptId is null || countAttemptId == Guid.Empty
            || countedInputTokens is null or < 1 or > 16384 || reservedOutputTokens is < 1 or > 16384)
            throw new ArgumentException("Generation requires a settled bounded count reservation.");
        RequestKind = kind;
        AttemptNumber = attemptNumber;
        CountAttemptId = countAttemptId;
        CountedInputTokens = countedInputTokens;
        ReservedInputTokens = countedInputTokens ?? 0;
        ReservedOutputTokens = reservedOutputTokens;
        ReservedUsd = reservedUsd;
        ModelCode = DictionaryQueryValue.Ascii(modelCode, 128);
        RatePolicyVersion = DictionaryQueryValue.Ascii(ratePolicyVersion, 64);
        State = DictionaryQueryAttemptState.Prepared;
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }

    public void Dispatch(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (State != DictionaryQueryAttemptState.Prepared || nowUtc < CreatedAtUtc)
            throw new InvalidOperationException("Only a prepared attempt can dispatch.");
        State = DictionaryQueryAttemptState.Dispatching;
        DispatchedAtUtc = nowUtc;
    }

    public void SettleCount(int inputTokens, DateTime nowUtc)
    {
        EnsureSettlement(nowUtc);
        if (RequestKind != DictionaryQueryRequestKind.InputCount || inputTokens is < 1 or > 16384)
            throw new ArgumentOutOfRangeException(nameof(inputTokens));
        CountedInputTokens = inputTokens;
        ActualUsd = 0;
        SettledAtUtc = nowUtc;
        State = DictionaryQueryAttemptState.Settled;
    }

    public void SettleGeneration(int inputTokens, int outputTokens, int reasoningTokens, decimal usd, DateTime nowUtc)
    {
        EnsureSettlement(nowUtc);
        if (RequestKind != DictionaryQueryRequestKind.Generation || inputTokens <= 0 || inputTokens > ReservedInputTokens
            || outputTokens < 0 || outputTokens > ReservedOutputTokens || reasoningTokens < 0 || reasoningTokens > outputTokens
            || usd < 0 || usd > ReservedUsd)
            throw new ArgumentException("Trustworthy usage must fit its original reservation.");
        ActualInputTokens = inputTokens;
        ActualOutputTokens = outputTokens;
        ActualReasoningTokens = reasoningTokens;
        ActualUsd = usd;
        SettledAtUtc = nowUtc;
        State = DictionaryQueryAttemptState.Settled;
    }

    public void MarkUnknown(string reason)
    {
        if (State != DictionaryQueryAttemptState.Dispatching)
            throw new InvalidOperationException("Only a possibly dispatched attempt has unknown billing.");
        State = DictionaryQueryAttemptState.Unknown;
        LastFailureCode = DictionaryQueryValue.Reason(reason);
    }

    public void CancelBeforeDispatch(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (State != DictionaryQueryAttemptState.Prepared || nowUtc < CreatedAtUtc)
            throw new InvalidOperationException("Dispatched reservations cannot be cancelled or refunded.");
        State = DictionaryQueryAttemptState.Cancelled;
        SettledAtUtc = nowUtc;
    }

    private void EnsureSettlement(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (State is not (DictionaryQueryAttemptState.Dispatching or DictionaryQueryAttemptState.Unknown)
            || DispatchedAtUtc is null || nowUtc < DispatchedAtUtc)
            throw new InvalidOperationException("Exactly one trustworthy settlement is permitted.");
    }

    public Guid OperationId { get; private set; }
    public Guid JobId { get; private set; }
    public DictionaryQueryRequestKind RequestKind { get; private set; }
    public int AttemptNumber { get; private set; }
    public DictionaryQueryAttemptState State { get; private set; }
    public Guid? CountAttemptId { get; private set; }
    public int? CountedInputTokens { get; private set; }
    public int ReservedInputTokens { get; private set; }
    public int ReservedOutputTokens { get; private set; }
    public decimal ReservedUsd { get; private set; }
    public int? ActualInputTokens { get; private set; }
    public int? ActualOutputTokens { get; private set; }
    public int? ActualReasoningTokens { get; private set; }
    public decimal? ActualUsd { get; private set; }
    public string ModelCode { get; private set; } = string.Empty;
    public string RatePolicyVersion { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? DispatchedAtUtc { get; private set; }
    public DateTime? SettledAtUtc { get; private set; }
    public string? LastFailureCode { get; private set; }
}
