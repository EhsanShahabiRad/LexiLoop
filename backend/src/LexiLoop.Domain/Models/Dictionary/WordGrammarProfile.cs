using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordGrammarProfile : BaseEntity
{
    private WordGrammarProfile()
    {
    }

    public WordGrammarProfile(
        Word word,
        WordSense? sense = null,
        Guid? partOfSpeechId = null,
        string? article = null,
        string? grammaticalGender = null,
        string? pluralForm = null,
        string? auxiliaryVerb = null,
        bool? isIrregular = null,
        bool? isReflexive = null,
        bool? isSeparable = null,
        string? transitivity = null,
        string? conjugationClass = null,
        string? comparative = null,
        string? superlative = null,
        string? notes = null,
        string? featuresJson = null,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceProfileId = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        sense?.EnsureBelongsToWord(word);

        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        SenseId = sense?.Id;
        PartOfSpeechId = partOfSpeechId;
        Article = NormalizeOptional(article);
        GrammaticalGender = NormalizeOptional(grammaticalGender);
        PluralForm = NormalizeOptional(pluralForm);
        AuxiliaryVerb = NormalizeOptional(auxiliaryVerb);
        IsIrregular = isIrregular;
        IsReflexive = isReflexive;
        IsSeparable = isSeparable;
        Transitivity = NormalizeOptional(transitivity);
        ConjugationClass = NormalizeOptional(conjugationClass);
        Comparative = NormalizeOptional(comparative);
        Superlative = NormalizeOptional(superlative);
        Notes = NormalizeOptional(notes);
        FeaturesJson = NormalizeOptional(featuresJson);
        SourceId = sourceId;
        ImportBatchId = importBatchId;
        SourceProfileId = NormalizeOptional(sourceProfileId);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? SenseId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public string? Article { get; private set; }

    public string? GrammaticalGender { get; private set; }

    public string? PluralForm { get; private set; }

    public string? AuxiliaryVerb { get; private set; }

    public bool? IsIrregular { get; private set; }

    public bool? IsReflexive { get; private set; }

    public bool? IsSeparable { get; private set; }

    public string? Transitivity { get; private set; }

    public string? ConjugationClass { get; private set; }

    public string? Comparative { get; private set; }

    public string? Superlative { get; private set; }

    public string? Notes { get; private set; }

    public string? FeaturesJson { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? ImportBatchId { get; private set; }

    public string? SourceProfileId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
