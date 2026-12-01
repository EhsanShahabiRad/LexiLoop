namespace LexiLoop.Domain.Models.Dictionary;

public enum DictionaryQueryExecutionState
{
    Queued,
    Running,
    Closed,
    Suspended
}

public enum DictionaryQueryDiscoveryState
{
    NotRequested,
    Pending,
    Running,
    Exhausted,
    Uncertain,
    Limited,
    Failed,
    Blocked
}

public enum DictionaryQueryPageState
{
    Pending,
    Running,
    Committed,
    Failed
}

public enum DictionaryQueryCandidateState
{
    Pending,
    Working,
    Usable,
    Unsupported,
    Blocked,
    Failed
}

public enum DictionaryQueryJobPurpose
{
    Discovery,
    Core,
    Assessment,
    Optional
}

public enum DictionaryQueryJobState
{
    Pending,
    InProgress,
    WaitingExternal,
    Completed,
    Failed,
    Cancelled
}

public enum DictionaryQueryRequestKind
{
    InputCount,
    Generation
}

public enum DictionaryQueryAttemptState
{
    Prepared,
    Dispatching,
    Settled,
    Cancelled,
    Unknown
}
