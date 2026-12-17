using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Domain.Tests;

public sealed class LeitnerReviewTests
{
    [Fact]
    public void CorrectAnswersAdvanceAndCapAtFiveWithDestinationIntervals()
    {
        var meaning = Create();
        var now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal(1, meaning.LeitnerBox);
        Assert.Null(meaning.NextReviewAtUtc);
        foreach (var (box, days) in new[] { (2, 3), (3, 7), (4, 14), (5, 30), (5, 30) })
        {
            meaning.RecordLeitnerReview(true, now);
            Assert.Equal(box, meaning.LeitnerBox);
            Assert.Equal(now.AddDays(days), meaning.NextReviewAtUtc);
            Assert.Equal(now, meaning.UpdatedAtUtc);
            now = meaning.NextReviewAtUtc!.Value;
        }
        Assert.Equal(5, meaning.ReviewCount);
        Assert.Equal(5, meaning.CorrectCount);
        Assert.Equal(LearningStatus.Mastered, meaning.LearningStatus);
    }

    [Fact]
    public void IncorrectAnswerResetsBoxAndPreservesLifetimeCounters()
    {
        var meaning = Create(); var now = DateTime.UtcNow;
        meaning.RecordLeitnerReview(true, now);
        now = meaning.NextReviewAtUtc!.Value;
        meaning.RecordLeitnerReview(false, now);
        Assert.Equal(1, meaning.LeitnerBox);
        Assert.Equal(now.AddDays(1), meaning.NextReviewAtUtc);
        Assert.Equal(2, meaning.ReviewCount);
        Assert.Equal(1, meaning.CorrectCount);
        Assert.Equal(1, meaning.IncorrectCount);
        Assert.Equal(LearningStatus.Learning, meaning.LearningStatus);
    }

    [Fact]
    public void EarlyOrNonUtcReviewCannotMutateProgress()
    {
        var meaning = Create(); var now = DateTime.UtcNow;
        Assert.Throws<ArgumentException>(() => meaning.RecordLeitnerReview(true, DateTime.SpecifyKind(now, DateTimeKind.Unspecified)));
        Assert.Equal(0, meaning.ReviewCount);
        meaning.RecordLeitnerReview(true, now);
        Assert.Throws<InvalidOperationException>(() => meaning.RecordLeitnerReview(false, now));
        Assert.Equal(1, meaning.ReviewCount); Assert.Equal(2, meaning.LeitnerBox);
    }

    private static UserMeaning Create()
    {
        var de = Guid.NewGuid(); var en = Guid.NewGuid();
        var pair = new UserLanguagePair(Guid.NewGuid(), de, en);
        var word = new Word("gehen", de); var lexeme = word.AddLexeme(Guid.NewGuid());
        var sense = lexeme.AddSense(); var translation = sense.AddTranslation(en, "go");
        return new UserMeaning(pair, translation, sense, lexeme, word);
    }
}
