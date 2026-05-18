using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordGrammarProfile : BaseEntity
{
    private WordGrammarProfile()
    {
    }

    public WordGrammarProfile(
        Word word,
        Guid? partOfSpeechId = null,
        string? article = null,
        string? gender = null,
        string? pluralForm = null,
        string? auxiliaryVerb = null,
        string? comparativeForm = null,
        string? superlativeForm = null,
        bool isIrregular = false,
        string? grammarNote = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        WordId = word.Id;
        PartOfSpeechId = partOfSpeechId;
        Article = NormalizeOptional(article);
        Gender = NormalizeOptional(gender);
        PluralForm = NormalizeOptional(pluralForm);
        AuxiliaryVerb = NormalizeOptional(auxiliaryVerb);
        ComparativeForm = NormalizeOptional(comparativeForm);
        SuperlativeForm = NormalizeOptional(superlativeForm);
        IsIrregular = isIrregular;
        GrammarNote = string.IsNullOrWhiteSpace(grammarNote) ? null : grammarNote.Trim();
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public string? Article { get; private set; }

    public string? Gender { get; private set; }

    public string? PluralForm { get; private set; }

    public string? AuxiliaryVerb { get; private set; }

    public string? ComparativeForm { get; private set; }

    public string? SuperlativeForm { get; private set; }

    public bool IsIrregular { get; private set; }

    public string? GrammarNote { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
