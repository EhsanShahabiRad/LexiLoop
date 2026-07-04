using LexiLoop.Domain.Models.Common;
using LexiLoop.Domain.Models.Languages;

namespace LexiLoop.Domain.Models.Collections;

public class Collection : AggregateRoot
{
    private readonly List<CollectionTag> _tags = [];

    private Collection()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    public Collection(
        UserLanguagePair languagePair,
        string name,
        CollectionKind kind = CollectionKind.Custom,
        string? color = null,
        bool isSystem = false,
        IEnumerable<string>? tags = null)
    {
        ArgumentNullException.ThrowIfNull(languagePair);

        LanguagePairId = languagePair.Id;
        Name = DomainGuard.RequireText(name, nameof(name));
        NormalizedName = Normalize(Name);
        Kind = kind;
        Color = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
        IsSystem = isSystem;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;

        if (tags is not null)
        {
            foreach (var tag in tags)
            {
                AddTag(tag);
            }
        }
    }

    public Guid LanguagePairId { get; private set; }

    public string Name { get; private set; }

    public string NormalizedName { get; private set; }

    public CollectionKind Kind { get; private set; }

    public string? Color { get; private set; }

    public bool IsSystem { get; private set; }

    public IReadOnlyCollection<string> Tags => _tags
        .Select(tag => tag.Name)
        .ToArray();

    public IReadOnlyCollection<CollectionTag> CollectionTags => _tags.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static Collection CreateLeitner(UserLanguagePair languagePair)
    {
        return new Collection(languagePair, "Leitner", CollectionKind.Leitner, isSystem: true);
    }

    public void Rename(string name)
    {
        if (IsSystem)
        {
            throw new InvalidOperationException("System collections cannot be renamed.");
        }

        Name = DomainGuard.RequireText(name, nameof(name));
        NormalizedName = Normalize(Name);
        Touch();
    }

    public void AddTag(string tag)
    {
        var collectionTag = new CollectionTag(this, tag);

        if (_tags.Any(existing => string.Equals(existing.NormalizedName, collectionTag.NormalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        _tags.Add(collectionTag);
        Touch();
    }

    public void RemoveTag(string tag)
    {
        var normalizedTag = CollectionTag.Normalize(tag);
        _tags.RemoveAll(existing => string.Equals(existing.NormalizedName, normalizedTag, StringComparison.OrdinalIgnoreCase));
        Touch();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    public static string Normalize(string name)
    {
        return DomainGuard.RequireText(name, nameof(name)).ToLowerInvariant();
    }
}
