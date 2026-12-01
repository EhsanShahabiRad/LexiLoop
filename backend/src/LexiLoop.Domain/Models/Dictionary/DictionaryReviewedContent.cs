using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordSense
{
    public void ApplyReviewedContent(Guid definitionLanguageId, string definitionText, string? usageNote,
        string? registerLabel, string? domainLabel, Guid sourceId, DateTime nowUtc)
    {
        DefinitionLanguageId = DomainGuard.RequireId(definitionLanguageId, nameof(definitionLanguageId));
        DefinitionText = DictionaryText.Identity(definitionText, nameof(definitionText));
        NormalizedDefinitionText = DictionaryText.OptionalIdentity(DefinitionText);
        UsageNote = DictionaryText.Optional(usageNote);
        RegisterLabel = DictionaryText.Optional(registerLabel);
        DomainLabel = DictionaryText.Optional(domainLabel);
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        SourceUrl = null;
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class SenseTranslation
{
    public void ApplyReviewedContent(string text, string? usageNote, string? registerLabel, Guid sourceId, DateTime nowUtc)
    {
        var normalized = DictionaryText.Identity(text, nameof(text));
        if (TranslationText != normalized) { TargetWordId = null; TargetWordLexemeId = null; }
        TranslationText = NormalizedTranslationText = normalized;
        SearchTranslationText = DictionaryText.Search(normalized, nameof(text));
        UsageNote = DictionaryText.Optional(usageNote);
        RegisterLabel = DictionaryText.Optional(registerLabel);
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class WordForm
{
    public void ApplyReviewedContent(string text, string? tense, string? mood, string? person, string? number,
        string? gender, string? grammaticalCase, string? degree, string? note, Guid sourceId, DateTime nowUtc)
    {
        FormText = NormalizedFormText = DictionaryText.Identity(text, nameof(text));
        SearchText = DictionaryText.Search(FormText, nameof(text));
        Tense = DictionaryText.Optional(tense); Mood = DictionaryText.Optional(mood);
        GrammaticalPerson = DictionaryText.Optional(person); GrammaticalNumber = DictionaryText.Optional(number);
        GrammaticalGender = DictionaryText.Optional(gender); GrammaticalCase = DictionaryText.Optional(grammaticalCase);
        Degree = DictionaryText.Optional(degree); GrammarNote = DictionaryText.Optional(note);
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class WordGrammarProfile
{
    public void ApplyReviewedContent(string? auxiliary, bool? irregular, bool? reflexive, bool? separable,
        string? transitivity, string? conjugation, string? notes, string? featuresJson, Guid sourceId, DateTime nowUtc)
    {
        PrimaryAuxiliaryVerb = DictionaryText.Optional(auxiliary); IsIrregular = irregular;
        IsReflexive = reflexive; IsSeparable = separable;
        Transitivity = DictionaryText.Optional(transitivity); ConjugationClass = DictionaryText.Optional(conjugation);
        Notes = DictionaryText.Optional(notes); FeaturesJson = DictionaryText.Optional(featuresJson);
        CoverageStatus = "partial";
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class Pronunciation
{
    public void ApplyReviewedContent(string text, string ipa, string? accent, string? region, Guid sourceId, DateTime nowUtc)
    {
        var normalized = DictionaryText.Identity(text, nameof(text));
        ipa = DomainGuard.RequireText(ipa, nameof(ipa));
        if (Text != normalized || Ipa != ipa) { AudioUrl = null; AudioFormat = null; }
        Text = NormalizedText = normalized; Ipa = ipa;
        Accent = DictionaryText.Optional(accent); Region = DictionaryText.Optional(region);
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class LexicalRelation
{
    public void ApplyReviewedContent(string text, Guid sourceId, DateTime nowUtc)
    {
        var normalized = DictionaryText.Identity(text, nameof(text));
        if (TargetText != normalized)
        {
            TargetWordId = TargetWordLexemeId = TargetSenseId = null;
            ResolutionStatus = LexicalRelationResolutionStatus.Unresolved;
        }
        TargetText = NormalizedTargetText = normalized;
        TargetSearchText = DictionaryText.Search(normalized, nameof(text));
        SourceId = DomainGuard.RequireId(sourceId, nameof(sourceId));
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}

public partial class DictionaryComponentState
{
    public void InvalidateAfterReviewedChange(bool directlyPatched, DateTime nowUtc)
    {
        ContentRevision = checked(ContentRevision + 1);
        ReviewedRevision = null; LastReviewSourceId = null; LastReviewedAtUtc = null; NextReviewAtUtc = null;
        CoverageStatus = DictionaryComponentCoverageStatus.Partial;
        if (ReviewStatus != DictionaryComponentReviewStatus.Rejected
            && (ReviewStatus != DictionaryComponentReviewStatus.NeedsReview || directlyPatched))
            ReviewStatus = DictionaryComponentReviewStatus.Unreviewed;
        UpdatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }
}
