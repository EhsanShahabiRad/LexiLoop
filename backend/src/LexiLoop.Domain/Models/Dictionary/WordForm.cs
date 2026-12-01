using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordForm : BaseEntity
{
    private WordForm()
    {
        FormType = string.Empty;
        FormText = string.Empty;
        NormalizedFormText = string.Empty;
        SearchText = string.Empty;
    }

    public WordForm(
        WordLexeme wordLexeme,
        string formType,
        string formText,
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
        Guid? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        FormType = DictionaryText.Search(formType, nameof(formType));
        FormText = DictionaryText.Identity(formText, nameof(formText));
        NormalizedFormText = DictionaryText.Identity(FormText, nameof(formText));
        SearchText = DictionaryText.Search(FormText, nameof(formText));
        Tense = DictionaryText.Optional(tense);
        Mood = DictionaryText.Optional(mood);
        GrammaticalPerson = DictionaryText.Optional(grammaticalPerson);
        GrammaticalNumber = DictionaryText.Optional(grammaticalNumber);
        GrammaticalGender = DictionaryText.Optional(grammaticalGender);
        GrammaticalCase = DictionaryText.Optional(grammaticalCase);
        Degree = DictionaryText.Optional(degree);
        GrammarNote = DictionaryText.Optional(grammarNote);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public string FormType { get; private set; }

    public string FormText { get; private set; }

    public string NormalizedFormText { get; private set; }

    public string SearchText { get; private set; }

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

    public WordLexeme WordLexeme { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToLexeme(WordLexeme wordLexeme)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        if (WordLexemeId != wordLexeme.Id)
        {
            throw new ArgumentException("Word form must belong to the supplied lexeme.", nameof(wordLexeme));
        }
    }

    public static string Normalize(string formText)
    {
        return DictionaryText.Identity(formText, nameof(formText));
    }
}
