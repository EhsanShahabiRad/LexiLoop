namespace LexiLoop.Domain.Models.Dictionary;

public enum DictionaryCorrectionOperationKind
{
    SenseInventory,
    TranslationCompletion,
    GrammarMorphology,
    LexicalRelations,
    Pronunciation,
    CoreCoverage
}

public enum DictionaryCorrectionStatus
{
    Pending,
    Stale,
    Approved,
    Denied,
    Applied
}

public enum DictionaryCorrectionReviewerKind { WindowsSid, AuthenticatedUser, System }

public enum DictionaryCorrectionReviewAction { Edited, Approved, Denied, Applied, Stale }

public enum DictionaryCorrectionStaleReason
{
    CanonicalContextChanged,
    ProfileChanged,
    OwnerContextUnavailable
}
