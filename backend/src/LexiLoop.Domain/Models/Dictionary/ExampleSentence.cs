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
        WordLexeme wordLexeme,
        string sourceSentence,
        WordSense? sense = null,
        SenseTranslation? senseTranslation = null,
        string? translatedSentence = null,
        Guid? targetLanguageId = null,
        string? difficultyLevel = null,
        string? note = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        sense?.EnsureBelongsToLexeme(wordLexeme);

        if (senseTranslation is not null)
        {
            if (sense is null)
            {
                throw new ArgumentException("A translated example requires its related sense.", nameof(senseTranslation));
            }

            senseTranslation.EnsureBelongsToSense(sense);
        }

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        SenseId = sense?.Id;
        SenseTranslationId = senseTranslation?.Id;
        SourceLanguageId = DomainGuard.RequireId(wordLexeme.Word.LanguageId, nameof(wordLexeme));
        SourceSentence = DictionaryText.Identity(sourceSentence, nameof(sourceSentence));
        NormalizedSourceSentence = DictionaryText.Identity(SourceSentence, nameof(sourceSentence));
        TargetLanguageId = senseTranslation?.TargetLanguageId ?? targetLanguageId;
        TranslatedSentence = DictionaryText.Optional(translatedSentence);
        NormalizedTranslatedSentence = DictionaryText.OptionalIdentity(TranslatedSentence);
        DifficultyLevel = DictionaryText.Optional(difficultyLevel);
        Note = DictionaryText.Optional(note);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public Guid? SenseId { get; private set; }

    public Guid? SenseTranslationId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public string SourceSentence { get; private set; }

    public string NormalizedSourceSentence { get; private set; }

    public Guid? TargetLanguageId { get; private set; }

    public string? TranslatedSentence { get; private set; }

    public string? NormalizedTranslatedSentence { get; private set; }

    public string? DifficultyLevel { get; private set; }

    public string? Note { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public WordLexeme WordLexeme { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string text)
    {
        return DictionaryText.Identity(text, nameof(text));
    }
}
