using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class DictionarySource : AggregateRoot
{
    private DictionarySource()
    {
        Name = string.Empty;
        Kind = DictionarySourceKind.Dataset;
    }

    public DictionarySource(
        string name,
        DictionarySourceKind kind,
        string? version = null,
        string? sourceUrl = null,
        string? licenseName = null,
        string? licenseUrl = null,
        string? attribution = null,
        string? notes = null,
        bool isActive = true)
    {
        Name = DomainGuard.RequireText(name, nameof(name));
        Kind = kind;
        Version = NormalizeOptional(version);
        SourceUrl = NormalizeOptional(sourceUrl);
        LicenseName = NormalizeOptional(licenseName);
        LicenseUrl = NormalizeOptional(licenseUrl);
        Attribution = NormalizeOptional(attribution);
        Notes = NormalizeOptional(notes);
        IsActive = isActive;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Name { get; private set; }

    public DictionarySourceKind Kind { get; private set; }

    public string? Version { get; private set; }

    public string? SourceUrl { get; private set; }

    public string? LicenseName { get; private set; }

    public string? LicenseUrl { get; private set; }

    public string? Attribution { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
