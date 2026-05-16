using LexiLoop.Domain.Models.Common;
using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Domain.Models.Collections;

public class CollectionItem : BaseEntity
{
    private CollectionItem()
    {
    }

    public CollectionItem(Collection collection, UserMeaning userMeaning)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(userMeaning);

        if (collection.LanguagePairId != userMeaning.LanguagePairId)
        {
            throw new ArgumentException("Collection and user meaning must belong to the same language pair.", nameof(userMeaning));
        }

        CollectionId = collection.Id;
        UserMeaningId = userMeaning.Id;
        AddedAtUtc = DomainGuard.UtcNow();
    }

    public Guid CollectionId { get; private set; }

    public Guid UserMeaningId { get; private set; }

    public DateTime AddedAtUtc { get; private set; }
}
