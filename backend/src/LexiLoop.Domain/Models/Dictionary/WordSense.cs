using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordSense : AggregateRoot
{
    private readonly List<SenseTranslation> _translations = [];
    private readonly List<ExampleSentence> _exampleSentences = [];

    private WordSense()
    {
    }

    public WordSense(
        Word word,
        Guid? partOfSpeechId = null,
        Guid? definitionLanguageId = null,
        string? definitionText = null,
        string? usageNote = null,
        string? registerLabel = null,
        string? domainLabel = null,
        string? senseKey = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceEntryId = null,
        string? sourceSenseId = null,
        string? sourceUrl = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        PartOfSpeechId = partOfSpeechId;
        DefinitionLanguageId = definitionLanguageId;
        DefinitionText = NormalizeOptional(definitionText);
        NormalizedDefinitionText = DefinitionText is null ? null : Normalize(DefinitionText);
        UsageNote = NormalizeOptional(usageNote);
        RegisterLabel = NormalizeOptional(registerLabel);
        DomainLabel = NormalizeOptional(domainLabel);
        SenseKey = NormalizeOptional(senseKey);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourceEntryId = NormalizeOptional(sourceEntryId);
        SourceSenseId = NormalizeOptional(sourceSenseId);
        SourceUrl = NormalizeOptional(sourceUrl);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public Guid? DefinitionLanguageId { get; private set; }

    public string? DefinitionText { get; private set; }

    public string? NormalizedDefinitionText { get; private set; }

    public string? UsageNote { get; private set; }

    public string? RegisterLabel { get; private set; }

    public string? DomainLabel { get; private set; }

    public string? SenseKey { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourceEntryId { get; private set; }

    public string? SourceSenseId { get; private set; }

    public string? SourceUrl { get; private set; }

    public IReadOnlyCollection<SenseTranslation> Translations => _translations.AsReadOnly();

    public IReadOnlyCollection<ExampleSentence> ExampleSentences => _exampleSentences.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToWord(Word word)
    {
        ArgumentNullException.ThrowIfNull(word);

        if (WordId != word.Id)
        {
            throw new ArgumentException("Word sense must belong to the supplied word.", nameof(word));
        }
    }

    public SenseTranslation AddTranslation(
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
        var translation = new SenseTranslation(
            this,
            targetLanguageId,
            translationText,
            targetWord,
            usageNote,
            registerLabel,
            confidence,
            displayOrder,
            sourceId,
            importBatchId,
            sourceTranslationId);

        _translations.Add(translation);
        Touch();

        return translation;
    }

    public ExampleSentence AddExampleSentence(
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
        var exampleSentence = new ExampleSentence(
            this,
            word,
            sourceSentence,
            translation,
            translatedSentence,
            targetLanguageId,
            difficultyLevel,
            note,
            displayOrder,
            sourceId,
            importBatchId,
            sourceExampleId);

        _exampleSentences.Add(exampleSentence);
        Touch();

        return exampleSentence;
    }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
