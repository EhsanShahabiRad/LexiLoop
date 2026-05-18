using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Word : AggregateRoot
{
    private readonly List<WordForm> _forms = [];

    private Word()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
    }

    public Word(string text, Guid languageId)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public Guid LanguageId { get; private set; }

    public IReadOnlyCollection<WordForm> Forms => _forms.AsReadOnly();

    public WordGrammarProfile? GrammarProfile { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void UpdateText(string text)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    public WordForm AddForm(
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
        var form = new WordForm(
            this,
            formType,
            formText,
            partOfSpeechId,
            tense,
            mood,
            grammaticalPerson,
            grammaticalNumber,
            grammaticalCase,
            gender,
            note,
            sortOrder);

        _forms.Add(form);
        Touch();

        return form;
    }

    public WordGrammarProfile SetGrammarProfile(
        Guid? partOfSpeechId = null,
        string? article = null,
        string? gender = null,
        string? pluralForm = null,
        string? auxiliaryVerb = null,
        string? comparativeForm = null,
        string? superlativeForm = null,
        bool isIrregular = false,
        string? grammarNote = null)
    {
        GrammarProfile = new WordGrammarProfile(
            this,
            partOfSpeechId,
            article,
            gender,
            pluralForm,
            auxiliaryVerb,
            comparativeForm,
            superlativeForm,
            isIrregular,
            grammarNote);

        Touch();

        return GrammarProfile;
    }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
