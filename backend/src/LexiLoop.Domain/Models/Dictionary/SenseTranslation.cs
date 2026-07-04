using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class SenseTranslation : AggregateRoot
{
    private SenseTranslation()
    {
        TranslationText = string.Empty;
        NormalizedTranslationText = string.Empty;
    }

    public SenseTranslation(
        WordSense sense,
        Guid targetLanguageId,
        string translationText,
        Word? targetWord = null,
        string? usageNote = null,
        string? registerLabel = null,
        decimal? confidence = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceTranslationId = null)
    {
        ArgumentNullException.ThrowIfNull(sense);

        SenseId = DomainGuard.RequireId(sense.Id, nameof(sense));
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));
        SetTargetWord(targetWord);
        TranslationText = DomainGuard.RequireText(translationText, nameof(translationText));
        NormalizedTranslationText = Normalize(TranslationText);
        UsageNote = NormalizeOptional(usageNote);
        RegisterLabel = NormalizeOptional(registerLabel);
        Confidence = confidence;
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourceTranslationId = NormalizeOptional(sourceTranslationId);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid SenseId { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public Guid? TargetWordId { get; private set; }

    public string TranslationText { get; private set; }

    public string NormalizedTranslationText { get; private set; }

    public string? UsageNote { get; private set; }

    public string? RegisterLabel { get; private set; }

    public decimal? Confidence { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourceTranslationId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToSense(WordSense sense)
    {
        ArgumentNullException.ThrowIfNull(sense);

        if (SenseId != sense.Id)
        {
            throw new ArgumentException("Sense translation must belong to the supplied sense.", nameof(sense));
        }
    }

    private void SetTargetWord(Word? targetWord)
    {
        if (targetWord is null)
        {
            TargetWordId = null;
            return;
        }

        if (targetWord.LanguageId != TargetLanguageId)
        {
            throw new ArgumentException("Target word language must match the translation target language.", nameof(targetWord));
        }

        TargetWordId = targetWord.Id;
    }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
