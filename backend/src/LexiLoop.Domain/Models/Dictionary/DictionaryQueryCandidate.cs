using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryCandidate : BaseEntity
{
    private DictionaryQueryCandidate() { }

    public DictionaryQueryCandidate(Guid operationId, Guid pageId, int ordinal, string pageCandidateReference,
        string lemma, string partOfSpeechCode, LexicalEntryKind entryKind,
        string? identityProfile, string? variantCode, DateTime nowUtc)
    {
        OperationId = DomainGuard.RequireId(operationId, nameof(operationId));
        PageId = DomainGuard.RequireId(pageId, nameof(pageId));
        if (ordinal is < 1 or > DictionaryQueryCapacity.MaximumCandidates) throw new ArgumentOutOfRangeException(nameof(ordinal));
        if (!System.Text.RegularExpressions.Regex.IsMatch(pageCandidateReference, "\\A[A-Za-z][A-Za-z0-9_]{0,63}\\z"))
            throw new ArgumentException("A safe page reference is required.", nameof(pageCandidateReference));
        if (!DictionaryQueryValue.PartsOfSpeech.Contains(partOfSpeechCode) || !Enum.IsDefined(entryKind))
            throw new ArgumentException("An approved lexical kind is required.");
        if (partOfSpeechCode == "verb")
        {
            if (identityProfile != "de-verb-lexical-identity-v1"
                || variantCode is not ("simple" or "separable_prefix_stress" or "inseparable_stem_stress"))
                throw new ArgumentException("A supported verb identity is required.");
        }
        else if (identityProfile is not null || variantCode is not null)
            throw new ArgumentException("Non-verbs cannot carry a verb identity.");
        Ordinal = ordinal;
        PageCandidateReference = pageCandidateReference;
        Lemma = DictionaryQueryValue.Identity(lemma);
        PartOfSpeechCode = partOfSpeechCode;
        EntryKind = entryKind;
        IdentityProfile = identityProfile;
        VariantCode = variantCode;
        State = partOfSpeechCode == "verb" ? DictionaryQueryCandidateState.Pending : DictionaryQueryCandidateState.Unsupported;
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        UpdatedAtUtc = nowUtc;
    }

    public void Bind(Guid wordLexemeId, DateTime nowUtc)
    {
        EnsureSupported(nowUtc);
        DomainGuard.RequireId(wordLexemeId, nameof(wordLexemeId));
        if (WordLexemeId.HasValue && WordLexemeId != wordLexemeId)
            throw new InvalidOperationException("A canonical binding cannot be replaced.");
        WordLexemeId = wordLexemeId;
        State = DictionaryQueryCandidateState.Working;
        UpdatedAtUtc = nowUtc;
    }

    public void MarkUsable(DateTime nowUtc)
    {
        EnsureSupported(nowUtc);
        if (WordLexemeId is null) throw new InvalidOperationException("Committed canonical binding is required.");
        State = DictionaryQueryCandidateState.Usable;
        LastFailureCode = null;
        UpdatedAtUtc = nowUtc;
    }

    public void Fail(string reason, bool blocked, DateTime nowUtc)
    {
        EnsureSupported(nowUtc);
        State = blocked ? DictionaryQueryCandidateState.Blocked : DictionaryQueryCandidateState.Failed;
        LastFailureCode = DictionaryQueryValue.Reason(reason);
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureSupported(DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
        if (PartOfSpeechCode != "verb" || nowUtc < UpdatedAtUtc
            || State is DictionaryQueryCandidateState.Blocked or DictionaryQueryCandidateState.Failed)
            throw new InvalidOperationException("A supported current candidate is required.");
    }

    public Guid OperationId { get; private set; }
    public Guid PageId { get; private set; }
    public int Ordinal { get; private set; }
    public string PageCandidateReference { get; private set; } = string.Empty;
    public string Lemma { get; private set; } = string.Empty;
    public string PartOfSpeechCode { get; private set; } = string.Empty;
    public LexicalEntryKind EntryKind { get; private set; }
    public string? IdentityProfile { get; private set; }
    public string? VariantCode { get; private set; }
    public Guid? WordLexemeId { get; private set; }
    public DictionaryQueryCandidateState State { get; private set; }
    public string? LastFailureCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
}
