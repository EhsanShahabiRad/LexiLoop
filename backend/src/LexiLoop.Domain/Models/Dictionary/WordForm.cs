using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordForm : BaseEntity
{
    private WordForm()
    {
        FormType = string.Empty;
        FormText = string.Empty;
        NormalizedForm = string.Empty;
    }

    public WordForm(
        Word word,
        string formType,
        string formText,
        Guid? partOfSpeechId = null,
        string? tense = null,
        string? mood = null,
        string? grammaticalPerson = null,
        string? grammaticalNumber = null,
        string? grammaticalCase = null,
        string? gender = null,
        string? note = null,
        int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(word);

        WordId = word.Id;
        PartOfSpeechId = partOfSpeechId;
        FormType = DomainGuard.RequireText(formType, nameof(formType)).ToLowerInvariant();
        FormText = DomainGuard.RequireText(formText, nameof(formText));
        NormalizedForm = Normalize(FormText);
        Tense = NormalizeOptional(tense);
        Mood = NormalizeOptional(mood);
        GrammaticalPerson = NormalizeOptional(grammaticalPerson);
        GrammaticalNumber = NormalizeOptional(grammaticalNumber);
        GrammaticalCase = NormalizeOptional(grammaticalCase);
        Gender = NormalizeOptional(gender);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        SortOrder = sortOrder;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public string FormType { get; private set; }

    public string FormText { get; private set; }

    public string NormalizedForm { get; private set; }

    public string? Tense { get; private set; }

    public string? Mood { get; private set; }

    public string? GrammaticalPerson { get; private set; }

    public string? GrammaticalNumber { get; private set; }

    public string? GrammaticalCase { get; private set; }

    public string? Gender { get; private set; }

    public string? Note { get; private set; }

    public int SortOrder { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string formText)
    {
        return DomainGuard.RequireText(formText, nameof(formText)).ToLowerInvariant();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }
}
