using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordSense : AggregateRoot
{
    private readonly List<SenseTranslation> _translations = [];

    private WordSense()
    {
    }

    public WordSense(
        WordLexeme wordLexeme,
        Guid? definitionLanguageId = null,
        string? definitionText = null,
        string? usageNote = null,
        string? registerLabel = null,
        string? domainLabel = null,
        string? senseKey = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        string? sourceUrl = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        DefinitionLanguageId = definitionLanguageId;
        DefinitionText = DictionaryText.Optional(definitionText);
        NormalizedDefinitionText = DictionaryText.OptionalIdentity(DefinitionText);
        UsageNote = DictionaryText.Optional(usageNote);
        RegisterLabel = DictionaryText.Optional(registerLabel);
        DomainLabel = DictionaryText.Optional(domainLabel);
        SenseKey = DictionaryText.Optional(senseKey);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        SourceUrl = DictionaryText.Optional(sourceUrl);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public Guid? DefinitionLanguageId { get; private set; }

    public string? DefinitionText { get; private set; }

    public string? NormalizedDefinitionText { get; private set; }

    public string? UsageNote { get; private set; }

    public string? RegisterLabel { get; private set; }

    public string? DomainLabel { get; private set; }

    public string? SenseKey { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public string? SourceUrl { get; private set; }

    public WordLexeme WordLexeme { get; private set; } = null!;

    public IReadOnlyCollection<SenseTranslation> Translations => _translations.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToLexeme(WordLexeme wordLexeme)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        if (WordLexemeId != wordLexeme.Id)
        {
            throw new ArgumentException("Word sense must belong to the supplied lexeme.", nameof(wordLexeme));
        }
    }

    public SenseTranslation AddTranslation(
        Guid targetLanguageId,
        string translationText,
        Word? targetWord = null,
        WordLexeme? targetWordLexeme = null,
        string? usageNote = null,
        string? registerLabel = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null)
    {
        var translation = new SenseTranslation(
            this,
            targetLanguageId,
            translationText,
            targetWord,
            targetWordLexeme,
            usageNote,
            registerLabel,
            featuresJson,
            displayOrder,
            sourceId);

        _translations.Add(translation);
        Touch();
        return translation;
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
