using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class DictionaryComponentState : BaseEntity
{
    private DictionaryComponentState()
    {
        CompletenessProfileVersion = string.Empty;
    }

    public DictionaryComponentState(
        WordLexeme wordLexeme,
        DictionaryComponentType componentType,
        DictionaryComponentCoverageStatus coverageStatus,
        DictionaryComponentReviewStatus reviewStatus,
        string completenessProfileVersion,
        WordSense? wordSense = null,
        Guid? referenceLanguageId = null,
        int contentRevision = 1,
        int? reviewedRevision = null,
        Guid? lastReviewSourceId = null,
        DateTime? lastReviewedAtUtc = null,
        DateTime? nextReviewAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        wordSense?.EnsureBelongsToLexeme(wordLexeme);
        ValidateScope(componentType, wordSense, referenceLanguageId);
        ValidateRevisions(contentRevision, reviewedRevision);

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        WordSense = wordSense;
        WordSenseId = wordSense?.Id;
        ReferenceLanguageId = RequireOptionalId(referenceLanguageId, nameof(referenceLanguageId));
        ComponentType = componentType;
        CoverageStatus = coverageStatus;
        ReviewStatus = reviewStatus;
        ContentRevision = contentRevision;
        ReviewedRevision = reviewedRevision;
        CompletenessProfileVersion = DictionaryText.Identity(
            completenessProfileVersion,
            nameof(completenessProfileVersion));
        LastReviewSourceId = RequireOptionalId(lastReviewSourceId, nameof(lastReviewSourceId));
        LastReviewedAtUtc = RequireOptionalUtc(lastReviewedAtUtc, nameof(lastReviewedAtUtc));
        NextReviewAtUtc = RequireOptionalUtc(nextReviewAtUtc, nameof(nextReviewAtUtc));
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public Guid? WordSenseId { get; private set; }

    public Guid? ReferenceLanguageId { get; private set; }

    public DictionaryComponentType ComponentType { get; private set; }

    public DictionaryComponentCoverageStatus CoverageStatus { get; private set; }

    public DictionaryComponentReviewStatus ReviewStatus { get; private set; }

    public int ContentRevision { get; private set; }

    public int? ReviewedRevision { get; private set; }

    public string CompletenessProfileVersion { get; private set; }

    public Guid? LastReviewSourceId { get; private set; }

    public DateTime? LastReviewedAtUtc { get; private set; }

    public DateTime? NextReviewAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public WordLexeme WordLexeme { get; private set; } = null!;

    public WordSense? WordSense { get; private set; }

    private static void ValidateScope(
        DictionaryComponentType componentType,
        WordSense? wordSense,
        Guid? referenceLanguageId)
    {
        var hasSense = wordSense is not null;
        var hasReferenceLanguage = referenceLanguageId.HasValue;

        var valid = componentType switch
        {
            DictionaryComponentType.SenseInventory
                or DictionaryComponentType.GrammarMorphology
                or DictionaryComponentType.Pronunciations => !hasSense && !hasReferenceLanguage,
            DictionaryComponentType.Translations
                or DictionaryComponentType.SenseDefinitions
                or DictionaryComponentType.SenseDetails
                or DictionaryComponentType.Examples => hasSense && hasReferenceLanguage,
            DictionaryComponentType.LexicalRelations => !hasReferenceLanguage,
            _ => false
        };

        if (!valid)
        {
            throw new ArgumentException("Dictionary component scope is invalid for the component type.");
        }
    }

    private static void ValidateRevisions(int contentRevision, int? reviewedRevision)
    {
        if (contentRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(contentRevision), "Content revision must be positive.");
        }

        if (reviewedRevision.HasValue
            && (reviewedRevision.Value <= 0 || reviewedRevision.Value > contentRevision))
        {
            throw new ArgumentOutOfRangeException(
                nameof(reviewedRevision),
                "Reviewed revision must be positive and cannot exceed the content revision.");
        }
    }

    private static Guid? RequireOptionalId(Guid? value, string paramName)
    {
        return value.HasValue ? DomainGuard.RequireId(value.Value, paramName) : null;
    }

    private static DateTime? RequireOptionalUtc(DateTime? value, string paramName)
    {
        return value.HasValue ? DomainGuard.RequireUtc(value.Value, paramName) : null;
    }
}
