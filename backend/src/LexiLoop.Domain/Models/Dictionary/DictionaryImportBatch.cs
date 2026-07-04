using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class DictionaryImportBatch : AggregateRoot
{
    private DictionaryImportBatch()
    {
        Status = DictionaryImportStatus.Pending;
    }

    public DictionaryImportBatch(
        DictionarySource source,
        string? sourceFileName = null,
        string? sourceFileHash = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        SourceId = DomainGuard.RequireId(source.Id, nameof(source));
        SourceFileName = NormalizeOptional(sourceFileName);
        SourceFileHash = NormalizeOptional(sourceFileHash);
        Status = DictionaryImportStatus.Pending;
        StartedAtUtc = DomainGuard.UtcNow();
        CreatedAtUtc = StartedAtUtc;
    }

    public Guid SourceId { get; private set; }

    public string? SourceFileName { get; private set; }

    public string? SourceFileHash { get; private set; }

    public DictionaryImportStatus Status { get; private set; }

    public DateTime StartedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public int ImportedEntryCount { get; private set; }

    public int SkippedEntryCount { get; private set; }

    public int ErrorCount { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
