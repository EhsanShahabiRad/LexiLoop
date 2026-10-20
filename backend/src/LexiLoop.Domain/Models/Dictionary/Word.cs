using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Word : AggregateRoot
{
    private readonly List<WordLexeme> _lexemes = [];

    private Word()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
        SearchText = string.Empty;
    }

    public Word(string text, Guid languageId, string? sortText = null)
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
        SearchText = string.Empty;
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        SetText(text, sortText);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid LanguageId { get; private set; }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public string SearchText { get; private set; }

    public string? SortText { get; private set; }

    public IReadOnlyCollection<WordLexeme> Lexemes => _lexemes.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void UpdateText(string text, string? sortText = null)
    {
        SetText(text, sortText);
        Touch();
    }

    public WordLexeme AddLexeme(
        Guid? partOfSpeechId = null,
        LexicalEntryKind entryKind = LexicalEntryKind.Word,
        string? lexemeKey = null,
        string? coverageStatus = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        string? sourceUrl = null)
    {
        var lexeme = new WordLexeme(
            this,
            partOfSpeechId,
            entryKind,
            lexemeKey,
            coverageStatus,
            featuresJson,
            displayOrder,
            sourceId,
            sourceUrl);

        _lexemes.Add(lexeme);
        Touch();
        return lexeme;
    }

    public static string Normalize(string text)
    {
        return DictionaryText.Identity(text, nameof(text));
    }

    public static string NormalizeSearch(string text)
    {
        return DictionaryText.Search(text, nameof(text));
    }

    private void SetText(string text, string? sortText)
    {
        Text = DictionaryText.Identity(text, nameof(text));
        NormalizedText = Normalize(Text);
        SearchText = NormalizeSearch(Text);
        SortText = DictionaryText.Optional(sortText);
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
