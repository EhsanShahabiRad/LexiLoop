using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class SenseTranslation : AggregateRoot
{
    private SenseTranslation()
    {
        TranslationText = string.Empty;
        NormalizedTranslationText = string.Empty;
        SearchTranslationText = string.Empty;
    }

    public SenseTranslation(
        WordSense sense,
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
        ArgumentNullException.ThrowIfNull(sense);

        Sense = sense;
        SenseId = DomainGuard.RequireId(sense.Id, nameof(sense));
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));
        SetTargets(targetWord, targetWordLexeme);
        TranslationText = DictionaryText.Identity(translationText, nameof(translationText));
        NormalizedTranslationText = DictionaryText.Identity(TranslationText, nameof(translationText));
        SearchTranslationText = DictionaryText.Search(TranslationText, nameof(translationText));
        UsageNote = DictionaryText.Optional(usageNote);
        RegisterLabel = DictionaryText.Optional(registerLabel);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid SenseId { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public Guid? TargetWordId { get; private set; }

    public Guid? TargetWordLexemeId { get; private set; }

    public string TranslationText { get; private set; }

    public string NormalizedTranslationText { get; private set; }

    public string SearchTranslationText { get; private set; }

    public string? UsageNote { get; private set; }

    public string? RegisterLabel { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public WordSense Sense { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToSense(WordSense sense)
    {
        ArgumentNullException.ThrowIfNull(sense);

        if (SenseId != sense.Id)
        {
            throw new ArgumentException("Sense translation must belong to the supplied sense.", nameof(sense));
        }
    }

    public static string Normalize(string text)
    {
        return DictionaryText.Identity(text, nameof(text));
    }

    private void SetTargets(Word? targetWord, WordLexeme? targetWordLexeme)
    {
        if (targetWord is null)
        {
            if (targetWordLexeme is not null)
            {
                throw new ArgumentException("A target lexeme requires its target word.", nameof(targetWordLexeme));
            }

            return;
        }

        if (targetWord.LanguageId != TargetLanguageId)
        {
            throw new ArgumentException("Target word language must match the translation target language.", nameof(targetWord));
        }

        targetWordLexeme?.EnsureBelongsToWord(targetWord);
        TargetWordId = targetWord.Id;
        TargetWordLexemeId = targetWordLexeme?.Id;
    }
}
