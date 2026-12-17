using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Learning;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfLeitnerReviewService(LexiLoopDbContext db, ICurrentUserService currentUser,
    IDateTimeProvider clock) : ILeitnerReviewService
{
    public async Task<LeitnerDeckDto> GetDeckAsync(Guid languagePairId, CancellationToken cancellationToken = default)
    {
        await EnsureOwnedPairAsync(languagePairId, cancellationToken);
        var now = clock.UtcNow;
        var members = Members(languagePairId).AsNoTracking();
        var groups = await members.GroupBy(item => item.LeitnerBox).Select(group => new
        {
            Box = group.Key, Count = group.Count(),
            Due = group.Count(item => item.NextReviewAtUtc == null || item.NextReviewAtUtc <= now),
            Reviewed = group.Count(item => item.ReviewCount > 0),
            Correct = group.Sum(item => item.CorrectCount), Incorrect = group.Sum(item => item.IncorrectCount)
        }).ToListAsync(cancellationToken);
        var cards = await (
            from meaning in members
            join translation in db.SenseTranslations.AsNoTracking() on meaning.SenseTranslationId equals translation.Id
            join sense in db.WordSenses.AsNoTracking() on translation.SenseId equals sense.Id
            join lexeme in db.WordLexemes.AsNoTracking() on sense.WordLexemeId equals lexeme.Id
            join word in db.Words.AsNoTracking() on lexeme.WordId equals word.Id
            join pos in db.PartsOfSpeech.AsNoTracking() on lexeme.PartOfSpeechId equals pos.Id
            where meaning.NextReviewAtUtc == null || meaning.NextReviewAtUtc <= now
            orderby meaning.NextReviewAtUtc ?? DateTime.MinValue, meaning.AddedAtUtc, meaning.Id
            select new LeitnerCardDto(meaning.Id, translation.Id, word.Text, translation.TranslationText,
                translation.ReferenceDefinitionText, pos.Name, meaning.LeitnerBox, meaning.ReviewCount, meaning.NextReviewAtUtc))
            .Take(20).ToListAsync(cancellationToken);
        return new LeitnerDeckDto(groups.Sum(item => item.Count), groups.Sum(item => item.Due),
            groups.Sum(item => item.Reviewed), groups.Sum(item => item.Correct), groups.Sum(item => item.Incorrect),
            Enumerable.Range(1, 5).Select(box => new LeitnerBoxProgressDto(box,
                groups.SingleOrDefault(item => item.Box == box)?.Count ?? 0)).ToArray(), cards);
    }

    public async Task<LeitnerReviewResultDto> SubmitAsync(Guid userMeaningId, SubmitLeitnerReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.ExpectedReviewCount is null or < 0 || !request.WasCorrect.HasValue)
            throw new ApplicationValidationException("A review version and an explicit answer are required.");
        await EnsureOwnedPairAsync(request.LanguagePairId, cancellationToken);
        var meaning = await Members(request.LanguagePairId).SingleOrDefaultAsync(item => item.Id == userMeaningId, cancellationToken)
            ?? throw new ApplicationValidationException("Meaning was not found in the current user's Leitner collection.");
        var now = clock.UtcNow;
        if (meaning.ReviewCount != request.ExpectedReviewCount || meaning.NextReviewAtUtc > now || meaning.LastReviewedAtUtc > now)
            throw new ConflictException("The review has changed or is no longer due. Reload the review queue.");
        meaning.RecordLeitnerReview(request.WasCorrect.Value, now);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(meaning).State = EntityState.Detached;
            throw new ConflictException("The review has changed. Reload the review queue.");
        }
        return new LeitnerReviewResultDto(meaning.LeitnerBox, meaning.ReviewCount, meaning.NextReviewAtUtc!.Value);
    }

    private IQueryable<UserMeaning> Members(Guid languagePairId) => db.UserMeanings.Where(meaning =>
        meaning.LanguagePairId == languagePairId && db.CollectionItems.Any(item => item.UserMeaningId == meaning.Id
            && db.Collections.Any(collection => collection.Id == item.CollectionId
                && collection.LanguagePairId == languagePairId && collection.IsSystem && collection.Kind == CollectionKind.Leitner)));

    private async Task EnsureOwnedPairAsync(Guid pairId, CancellationToken cancellationToken)
    {
        if (!await db.UserLanguagePairs.AnyAsync(pair => pair.Id == pairId && pair.UserId == currentUser.UserId, cancellationToken))
            throw new ApplicationValidationException("Language pair was not found for the current user.");
    }
}
