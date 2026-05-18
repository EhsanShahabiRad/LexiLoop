using LexiLoop.Domain.Models.Common;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;

namespace LexiLoop.Domain.Models.Learning;

public class UserMeaning : AggregateRoot
{
    private UserMeaning()
    {
    }

    public UserMeaning(UserLanguagePair languagePair, Meaning meaning)
        : this(languagePair, meaning, meaning.SourceLanguageId)
    {
    }

    public UserMeaning(UserLanguagePair languagePair, Meaning meaning, Guid meaningSourceLanguageId)
    {
        ArgumentNullException.ThrowIfNull(languagePair);
        ArgumentNullException.ThrowIfNull(meaning);

        if (meaningSourceLanguageId != languagePair.SourceLanguageId)
        {
            throw new ArgumentException("Meaning source language must match the language pair source language.", nameof(meaning));
        }

        if (meaning.TargetLanguageId != languagePair.TargetLanguageId)
        {
            throw new ArgumentException("Meaning target language must match the language pair target language.", nameof(meaning));
        }

        LanguagePairId = languagePair.Id;
        MeaningId = meaning.Id;
        LearningStatus = LearningStatus.New;
        AddedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = AddedAtUtc;
    }

    public Guid LanguagePairId { get; private set; }

    public Guid MeaningId { get; private set; }

    public LearningStatus LearningStatus { get; private set; }

    public int ReviewCount { get; private set; }

    public int CorrectCount { get; private set; }

    public int IncorrectCount { get; private set; }

    public DateTime? LastReviewedAtUtc { get; private set; }

    public DateTime? NextReviewAtUtc { get; private set; }

    public DateTime AddedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void ChangeLearningStatus(LearningStatus status)
    {
        LearningStatus = status;
        Touch();
    }

    public void RecordReview(bool wasCorrect, DateTime reviewedAtUtc, DateTime? nextReviewAtUtc = null)
    {
        LastReviewedAtUtc = DomainGuard.RequireUtc(reviewedAtUtc, nameof(reviewedAtUtc));

        if (nextReviewAtUtc.HasValue)
        {
            NextReviewAtUtc = DomainGuard.RequireUtc(nextReviewAtUtc.Value, nameof(nextReviewAtUtc));
        }

        ReviewCount++;

        if (wasCorrect)
        {
            CorrectCount++;
        }
        else
        {
            IncorrectCount++;
        }

        Touch();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
