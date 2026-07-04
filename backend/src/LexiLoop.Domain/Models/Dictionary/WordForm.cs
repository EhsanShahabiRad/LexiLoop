using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordForm : BaseEntity
{
    private WordForm()
    {
        FormType = string.Empty;
        FormText = string.Empty;
        NormalizedFormText = string.Empty;
    }

    public WordForm(
        Word word,
        WordSense? sense,
        string formType,
        string formText,
        Guid? partOfSpeechId = null,
        string? tense = null,
        string? mood = null,
        string? grammaticalPerson = null,
        string? grammaticalNumber = null,
        string? grammaticalGender = null,
        string? grammaticalCase = null,
        string? degree = null,
        string? grammarNote = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceFormId = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        sense?.EnsureBelongsToWord(word);

        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        SenseId = sense?.Id;
        PartOfSpeechId = partOfSpeechId;
        FormType = DomainGuard.RequireText(formType, nameof(formType)).ToLowerInvariant();
        FormText = DomainGuard.RequireText(formText, nameof(formText));
        NormalizedFormText = Normalize(FormText);
        Tense = NormalizeOptional(tense);
        Mood = NormalizeOptional(mood);
        GrammaticalPerson = NormalizeOptional(grammaticalPerson);
        GrammaticalNumber = NormalizeOptional(grammaticalNumber);
        GrammaticalGender = NormalizeOptional(grammaticalGender);
        GrammaticalCase = NormalizeOptional(grammaticalCase);
        Degree = NormalizeOptional(degree);
        GrammarNote = NormalizeOptional(grammarNote);
        FeaturesJson = NormalizeOptional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourceFormId = NormalizeOptional(sourceFormId);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? SenseId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public string FormType { get; private set; }

    public string FormText { get; private set; }

    public string NormalizedFormText { get; private set; }

    public string? Tense { get; private set; }

    public string? Mood { get; private set; }

    public string? GrammaticalPerson { get; private set; }

    public string? GrammaticalNumber { get; private set; }

    public string? GrammaticalGender { get; private set; }

    public string? GrammaticalCase { get; private set; }

    public string? Degree { get; private set; }

    public string? GrammarNote { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourceFormId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string formText)
    {
        return DomainGuard.RequireText(formText, nameof(formText)).ToLowerInvariant();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
