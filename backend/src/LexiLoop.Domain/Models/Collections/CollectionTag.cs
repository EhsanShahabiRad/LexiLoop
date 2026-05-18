using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Collections;

public class CollectionTag : BaseEntity
{
    private CollectionTag()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    public CollectionTag(Collection collection, string name)
    {
        ArgumentNullException.ThrowIfNull(collection);

        CollectionId = collection.Id;
        Name = DomainGuard.RequireText(name, nameof(name));
        NormalizedName = Normalize(Name);
        CreatedAtUtc = DomainGuard.UtcNow();
    }

    public Guid CollectionId { get; private set; }

    public string Name { get; private set; }

    public string NormalizedName { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public static string Normalize(string name)
    {
        return DomainGuard.RequireText(name, nameof(name)).ToLowerInvariant();
    }
}
