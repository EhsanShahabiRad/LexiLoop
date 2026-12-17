using LexiLoop.Domain.Models.Common;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;

namespace LexiLoop.Domain.Models.Learning;

public class UserMeaning : AggregateRoot
{
    private UserMeaning()
    {
    }

    public UserMeaning(
        UserLanguagePair languagePair,
        SenseTranslation senseTranslation,
        WordSense sense,
        WordLexeme wordLexeme,
        Word sourceWord)
    {
        ArgumentNullException.ThrowIfNull(languagePair);
        ArgumentNullException.ThrowIfNull(senseTranslation);
        ArgumentNullException.ThrowIfNull(sense);
        ArgumentNullException.ThrowIfNull(wordLexeme);
        ArgumentNullException.ThrowIfNull(sourceWord);

        wordLexeme.EnsureBelongsToWord(sourceWord);
        sense.EnsureBelongsToLexeme(wordLexeme);
        senseTranslation.EnsureBelongsToSense(sense);

        if (sourceWord.LanguageId != languagePair.SourceLanguageId)
        {
            throw new ArgumentException("Sense translation source language must match the language pair source language.", nameof(sourceWord));
        }

        if (senseTranslation.TargetLanguageId != languagePair.TargetLanguageId)
        {
            throw new ArgumentException("Sense translation target language must match the language pair target language.", nameof(senseTranslation));
        }

        LanguagePairId = languagePair.Id;
        SenseTranslationId = senseTranslation.Id;
        LearningStatus = LearningStatus.New;
        AddedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = AddedAtUtc;
    }

    public Guid LanguagePairId { get; private set; }

    public Guid SenseTranslationId { get; private set; }

    public LearningStatus LearningStatus { get; private set; }

    public int ReviewCount { get; private set; }

    public int LeitnerBox { get; private set; } = 1;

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

    public void RecordLeitnerReview(bool wasCorrect, DateTime reviewedAtUtc)
    {
        DomainGuard.RequireUtc(reviewedAtUtc, nameof(reviewedAtUtc));
        if (NextReviewAtUtc > reviewedAtUtc || LastReviewedAtUtc > reviewedAtUtc)
            throw new InvalidOperationException("The meaning is not due for review.");

        var nextBox = wasCorrect ? Math.Min(LeitnerBox + 1, 5) : 1;
        var intervalDays = nextBox switch { 1 => 1, 2 => 3, 3 => 7, 4 => 14, _ => 30 };
        var nextReview = reviewedAtUtc.AddDays(intervalDays);
        RecordReview(wasCorrect, reviewedAtUtc, nextReview);
        LeitnerBox = nextBox;
        LearningStatus = nextBox switch
        {
            <= 2 => LearningStatus.Learning,
            <= 4 => LearningStatus.Learned,
            _ => LearningStatus.Mastered
        };
        UpdatedAtUtc = reviewedAtUtc;
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
