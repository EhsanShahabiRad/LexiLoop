using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class ExampleSentence : BaseEntity
{
    private ExampleSentence()
    {
        SourceSentence = string.Empty;
        NormalizedSourceSentence = string.Empty;
    }

    public ExampleSentence(
        WordSense sense,
        Word word,
        string sourceSentence,
        SenseTranslation? translation = null,
        string? translatedSentence = null,
        Guid? targetLanguageId = null,
        string? difficultyLevel = null,
        string? note = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceExampleId = null)
    {
        ArgumentNullException.ThrowIfNull(sense);
        ArgumentNullException.ThrowIfNull(word);

        sense.EnsureBelongsToWord(word);
        translation?.EnsureBelongsToSense(sense);

        SenseId = DomainGuard.RequireId(sense.Id, nameof(sense));
        SenseTranslationId = translation?.Id;
        SourceLanguageId = DomainGuard.RequireId(word.LanguageId, nameof(word.LanguageId));
        SourceSentence = DomainGuard.RequireText(sourceSentence, nameof(sourceSentence));
        NormalizedSourceSentence = Normalize(SourceSentence);
        TargetLanguageId = translation?.TargetLanguageId ?? targetLanguageId;
        TranslatedSentence = NormalizeOptional(translatedSentence);
        NormalizedTranslatedSentence = TranslatedSentence is null ? null : Normalize(TranslatedSentence);
        DifficultyLevel = NormalizeOptionalLabel(difficultyLevel);
        Note = NormalizeOptional(note);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourceExampleId = NormalizeOptional(sourceExampleId);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid SenseId { get; private set; }

    public Guid? SenseTranslationId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public string SourceSentence { get; private set; }

    public string NormalizedSourceSentence { get; private set; }

    public Guid? TargetLanguageId { get; private set; }

    public string? TranslatedSentence { get; private set; }

    public string? NormalizedTranslatedSentence { get; private set; }

    public string? DifficultyLevel { get; private set; }

    public string? Note { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourceExampleId { get; private set; }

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

    private static string? NormalizeOptionalLabel(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }
}
