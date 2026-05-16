using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Languages;

public class UserLanguagePair : AggregateRoot
{
    private UserLanguagePair()
    {
    }

    public UserLanguagePair(Guid userId, Guid sourceLanguageId, Guid targetLanguageId)
    {
        UserId = DomainGuard.RequireId(userId, nameof(userId));
        SourceLanguageId = DomainGuard.RequireId(sourceLanguageId, nameof(sourceLanguageId));
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));

        if (SourceLanguageId == TargetLanguageId)
        {
            throw new ArgumentException("Source and target languages must be different.", nameof(targetLanguageId));
        }

        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid UserId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }
}
