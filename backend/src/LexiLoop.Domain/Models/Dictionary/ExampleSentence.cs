using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class ExampleSentence : BaseEntity
{
    private ExampleSentence()
    {
        SourceSentence = string.Empty;
        TranslatedSentence = string.Empty;
    }

    public ExampleSentence(
        Meaning meaning,
        string sourceSentence,
        string translatedSentence,
        string? difficultyLevel = null,
        string? note = null,
        string? sourceProvider = null,
        string? providerReference = null,
        int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(meaning);

        MeaningId = meaning.Id;
        SourceLanguageId = DomainGuard.RequireId(meaning.SourceLanguageId, nameof(meaning.SourceLanguageId));
        TargetLanguageId = DomainGuard.RequireId(meaning.TargetLanguageId, nameof(meaning.TargetLanguageId));
        SourceSentence = DomainGuard.RequireText(sourceSentence, nameof(sourceSentence));
        TranslatedSentence = DomainGuard.RequireText(translatedSentence, nameof(translatedSentence));
        DifficultyLevel = NormalizeOptional(difficultyLevel);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        SourceProvider = NormalizeOptional(sourceProvider);
        ProviderReference = string.IsNullOrWhiteSpace(providerReference) ? null : providerReference.Trim();
        SortOrder = sortOrder;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid MeaningId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public string SourceSentence { get; private set; }

    public string TranslatedSentence { get; private set; }

    public string? DifficultyLevel { get; private set; }

    public string? Note { get; private set; }

    public string? SourceProvider { get; private set; }

    public string? ProviderReference { get; private set; }

    public int SortOrder { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }
}
