using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Pronunciation : BaseEntity
{
    private Pronunciation()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
    }

    public Pronunciation(
        Word word,
        string text,
        WordSense? sense = null,
        string? ipa = null,
        string? accent = null,
        string? region = null,
        string? audioUrl = null,
        string? audioFormat = null,
        Guid? audioAssetId = null,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourcePronunciationId = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        sense?.EnsureBelongsToWord(word);

        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        SenseId = sense?.Id;
        LanguageId = DomainGuard.RequireId(word.LanguageId, nameof(word.LanguageId));
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        Ipa = NormalizeOptional(ipa);
        Accent = NormalizeOptional(accent);
        Region = NormalizeOptional(region);
        AudioUrl = NormalizeOptional(audioUrl);
        AudioFormat = NormalizeOptional(audioFormat);
        AudioAssetId = audioAssetId;
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourcePronunciationId = NormalizeOptional(sourcePronunciationId);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? SenseId { get; private set; }

    public Guid LanguageId { get; private set; }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public string? Ipa { get; private set; }

    public string? Accent { get; private set; }

    public string? Region { get; private set; }

    public string? AudioUrl { get; private set; }

    public string? AudioFormat { get; private set; }

    public Guid? AudioAssetId { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourcePronunciationId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
