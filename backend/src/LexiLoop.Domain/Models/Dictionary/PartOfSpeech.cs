using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class PartOfSpeech : AggregateRoot
{
    private PartOfSpeech()
    {
        Name = string.Empty;
        Code = string.Empty;
    }

    public PartOfSpeech(string name, string code, int sortOrder = 0)
    {
        Name = DomainGuard.RequireText(name, nameof(name));
        Code = DomainGuard.RequireText(code, nameof(code)).ToLowerInvariant();
        SortOrder = sortOrder;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Name { get; private set; }

    public string Code { get; private set; }

    public int SortOrder { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }
}
