using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Meaning : AggregateRoot
{
    private readonly List<ExampleSentence> _exampleSentences = [];

    private Meaning()
    {
        MeaningText = string.Empty;
        NormalizedMeaning = string.Empty;
    }

    public Meaning(
        Word word,
        Guid partOfSpeechId,
        string meaningText,
        Guid targetLanguageId,
        string? usageNote = null,
        string? sourceProvider = null,
        string? providerReference = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        SetWord(word);
        PartOfSpeechId = DomainGuard.RequireId(partOfSpeechId, nameof(partOfSpeechId));
        MeaningText = DomainGuard.RequireText(meaningText, nameof(meaningText));
        NormalizedMeaning = Normalize(MeaningText);
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));
        UsageNote = string.IsNullOrWhiteSpace(usageNote) ? null : usageNote.Trim();
        SourceProvider = NormalizeOptional(sourceProvider);
        ProviderReference = string.IsNullOrWhiteSpace(providerReference) ? null : providerReference.Trim();

        if (SourceLanguageId == TargetLanguageId)
        {
            throw new ArgumentException("Meaning target language must differ from the source word language.", nameof(targetLanguageId));
        }

        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;

        EnsureSourceLanguageMatches(word);
    }

    public Guid WordId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public Guid PartOfSpeechId { get; private set; }

    public string MeaningText { get; private set; }

    public string NormalizedMeaning { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public string? UsageNote { get; private set; }

    public string? SourceProvider { get; private set; }

    public string? ProviderReference { get; private set; }

    public IReadOnlyCollection<ExampleSentence> ExampleSentences => _exampleSentences.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureSourceLanguageMatches(Word word)
    {
        ArgumentNullException.ThrowIfNull(word);

        if (WordId != word.Id)
        {
            throw new ArgumentException("Meaning must be validated against its related word.", nameof(word));
        }

        var wordLanguageId = DomainGuard.RequireId(word.LanguageId, nameof(word.LanguageId));

        // Source language is derived from Word and restored after persistence materialization.
        if (SourceLanguageId == Guid.Empty)
        {
            SourceLanguageId = wordLanguageId;
        }

        EnsureSourceLanguageMatches(wordLanguageId);
    }

    public ExampleSentence AddExampleSentence(
        string sourceSentence,
        string translatedSentence,
        string? difficultyLevel = null,
        string? note = null,
        string? sourceProvider = null,
        string? providerReference = null,
        int sortOrder = 0)
    {
        var exampleSentence = new ExampleSentence(
            this,
            sourceSentence,
            translatedSentence,
            difficultyLevel,
            note,
            sourceProvider,
            providerReference,
            sortOrder);

        _exampleSentences.Add(exampleSentence);
        Touch();

        return exampleSentence;
    }

    public static string Normalize(string meaningText)
    {
        return DomainGuard.RequireText(meaningText, nameof(meaningText)).ToLowerInvariant();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    private void SetWord(Word word)
    {
        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        SourceLanguageId = DomainGuard.RequireId(word.LanguageId, nameof(word.LanguageId));
    }

    private void EnsureSourceLanguageMatches(Guid wordLanguageId)
    {
        var requiredSourceLanguageId = DomainGuard.RequireId(wordLanguageId, nameof(wordLanguageId));

        if (SourceLanguageId != requiredSourceLanguageId)
        {
            throw new InvalidOperationException("Meaning source language must match the related word language.");
        }
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }
}
