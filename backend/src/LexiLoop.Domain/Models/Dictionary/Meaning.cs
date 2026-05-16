using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Meaning : AggregateRoot
{
    private Meaning()
    {
        MeaningText = string.Empty;
        NormalizedMeaning = string.Empty;
    }

    public Meaning(Word word, Guid partOfSpeechId, string meaningText, Guid targetLanguageId)
    {
        ArgumentNullException.ThrowIfNull(word);

        WordId = word.Id;
        SourceLanguageId = word.LanguageId;
        PartOfSpeechId = DomainGuard.RequireId(partOfSpeechId, nameof(partOfSpeechId));
        MeaningText = DomainGuard.RequireText(meaningText, nameof(meaningText));
        NormalizedMeaning = Normalize(MeaningText);
        TargetLanguageId = DomainGuard.RequireId(targetLanguageId, nameof(targetLanguageId));

        if (SourceLanguageId == TargetLanguageId)
        {
            throw new ArgumentException("Meaning target language must differ from the source word language.", nameof(targetLanguageId));
        }

        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid SourceLanguageId { get; private set; }

    public Guid PartOfSpeechId { get; private set; }

    public string MeaningText { get; private set; }

    public string NormalizedMeaning { get; private set; }

    public Guid TargetLanguageId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string meaningText)
    {
        return DomainGuard.RequireText(meaningText, nameof(meaningText)).ToLowerInvariant();
    }
}
