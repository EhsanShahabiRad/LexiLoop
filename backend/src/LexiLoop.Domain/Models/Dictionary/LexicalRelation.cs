using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class LexicalRelation : BaseEntity
{
    private LexicalRelation()
    {
        RelationType = string.Empty;
        TargetText = string.Empty;
        NormalizedTargetText = string.Empty;
        TargetSearchText = string.Empty;
        ResolutionStatus = LexicalRelationResolutionStatus.Unresolved;
    }

    public LexicalRelation(
        WordLexeme sourceWordLexeme,
        string relationType,
        Guid targetLanguageId,
        string targetText,
        WordSense? sourceSense = null,
        Word? targetWord = null,
        WordLexeme? targetWordLexeme = null,
        WordSense? targetSense = null,
        LexicalRelationResolutionStatus resolutionStatus = LexicalRelationResolutionStatus.Unresolved,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(sourceWordLexeme);

        sourceSense?.EnsureBelongsToLexeme(sourceWordLexeme);
        ValidateTarget(targetWord, targetWordLexeme, targetSense, targetLanguageId);

        SourceWordLexeme = sourceWordLexeme;
        SourceWordLexemeId = DomainGuard.RequireId(sourceWordLexeme.Id, nameof(sourceWordLexeme));
        SourceSenseId = sourceSense?.Id;
        RelationType = DictionaryText.Search(relationType, nameof(relationType));
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));
        TargetText = DictionaryText.Identity(targetText, nameof(targetText));
        NormalizedTargetText = DictionaryText.Identity(TargetText, nameof(targetText));
        TargetSearchText = DictionaryText.Search(TargetText, nameof(targetText));
        TargetWordId = targetWord?.Id;
        TargetWordLexemeId = targetWordLexeme?.Id;
        TargetSenseId = targetSense?.Id;
        ResolutionStatus = resolutionStatus;
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid SourceWordLexemeId { get; private set; }

    public Guid? SourceSenseId { get; private set; }

    public string RelationType { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public string TargetText { get; private set; }

    public string NormalizedTargetText { get; private set; }

    public string TargetSearchText { get; private set; }

    public Guid? TargetWordId { get; private set; }

    public Guid? TargetWordLexemeId { get; private set; }

    public Guid? TargetSenseId { get; private set; }

    public LexicalRelationResolutionStatus ResolutionStatus { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public WordLexeme SourceWordLexeme { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    private static void ValidateTarget(
        Word? targetWord,
        WordLexeme? targetWordLexeme,
        WordSense? targetSense,
        Guid targetLanguageId)
    {
        if (targetWord is not null && targetWord.LanguageId != targetLanguageId)
        {
            throw new ArgumentException("Target word language must match the relation target language.", nameof(targetWord));
        }

        if (targetWordLexeme is not null)
        {
            if (targetWord is null)
            {
                throw new ArgumentException("A target lexeme requires its target word.", nameof(targetWordLexeme));
            }

            targetWordLexeme.EnsureBelongsToWord(targetWord);
        }

        if (targetSense is not null)
        {
            if (targetWordLexeme is null)
            {
                throw new ArgumentException("A target sense requires its target lexeme.", nameof(targetSense));
            }

            targetSense.EnsureBelongsToLexeme(targetWordLexeme);
        }
    }
}
