using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Languages;

public class Language : AggregateRoot
{
    private Language()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Language(string code, string name, string? nativeName = null, int sortOrder = 0)
    {
        Code = NormalizeCode(code);
        Name = DomainGuard.RequireText(name, nameof(name));
        NativeName = string.IsNullOrWhiteSpace(nativeName) ? null : nativeName.Trim();
        SortOrder = sortOrder;
        IsActive = true;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string? NativeName { get; private set; }

    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void Rename(string name, string? nativeName = null)
    {
        Name = DomainGuard.RequireText(name, nameof(name));
        NativeName = string.IsNullOrWhiteSpace(nativeName) ? null : nativeName.Trim();
        Touch();
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    private static string NormalizeCode(string code)
    {
        return DomainGuard.RequireText(code, nameof(code)).ToLowerInvariant();
    }
}
