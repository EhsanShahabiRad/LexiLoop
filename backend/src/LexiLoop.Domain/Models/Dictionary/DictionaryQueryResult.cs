using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class DictionaryQueryResult : BaseEntity
{
    private DictionaryQueryResult() { }

    public DictionaryQueryResult(Guid operationId, Guid wordLexemeId, int ordinal, long visibleRevision, DateTime nowUtc)
    {
        OperationId = DomainGuard.RequireId(operationId, nameof(operationId));
        WordLexemeId = DomainGuard.RequireId(wordLexemeId, nameof(wordLexemeId));
        if (ordinal is < 1 or > 4096 || visibleRevision <= 0)
            throw new ArgumentOutOfRangeException(nameof(ordinal));
        Ordinal = ordinal;
        VisibleRevision = visibleRevision;
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }

    public Guid OperationId { get; private set; }
    public Guid WordLexemeId { get; private set; }
    public int Ordinal { get; private set; }
    public long VisibleRevision { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
}
