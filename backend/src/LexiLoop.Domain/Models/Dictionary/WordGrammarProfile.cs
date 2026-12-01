using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordGrammarProfile : BaseEntity
{
    private WordGrammarProfile()
    {
        ProfileType = string.Empty;
    }

    public WordGrammarProfile(
        WordLexeme wordLexeme,
        string profileType,
        string? coverageStatus = null,
        string? article = null,
        string? grammaticalGender = null,
        string? primaryAuxiliaryVerb = null,
        bool? isIrregular = null,
        bool? isReflexive = null,
        bool? isSeparable = null,
        string? transitivity = null,
        string? conjugationClass = null,
        string? notes = null,
        string? featuresJson = null,
        Guid? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        ProfileType = DictionaryText.Search(profileType, nameof(profileType));
        CoverageStatus = DictionaryText.Optional(coverageStatus);
        Article = DictionaryText.Optional(article);
        GrammaticalGender = DictionaryText.Optional(grammaticalGender);
        PrimaryAuxiliaryVerb = DictionaryText.Optional(primaryAuxiliaryVerb);
        IsIrregular = isIrregular;
        IsReflexive = isReflexive;
        IsSeparable = isSeparable;
        Transitivity = DictionaryText.Optional(transitivity);
        ConjugationClass = DictionaryText.Optional(conjugationClass);
        Notes = DictionaryText.Optional(notes);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public string ProfileType { get; private set; }

    public string? CoverageStatus { get; private set; }

    public string? Article { get; private set; }

    public string? GrammaticalGender { get; private set; }

    public string? PrimaryAuxiliaryVerb { get; private set; }

    public bool? IsIrregular { get; private set; }

    public bool? IsReflexive { get; private set; }

    public bool? IsSeparable { get; private set; }

    public string? Transitivity { get; private set; }

    public string? ConjugationClass { get; private set; }

    public string? Notes { get; private set; }

    public string? FeaturesJson { get; private set; }

    public Guid? SourceId { get; private set; }

    public WordLexeme WordLexeme { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }
}
