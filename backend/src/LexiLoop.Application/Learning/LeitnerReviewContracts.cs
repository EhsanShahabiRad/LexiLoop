namespace LexiLoop.Application.Learning;

public sealed record LeitnerCardDto(
    Guid UserMeaningId, Guid SenseTranslationId, string WordText, string TranslationText,
    string? ReferenceDefinition, string? PartOfSpeechName, int LeitnerBox, int ReviewCount,
    DateTime? NextReviewAtUtc);

public sealed record LeitnerBoxProgressDto(int Box, int Count);

public sealed record LeitnerDeckDto(
    int TotalCount, int DueCount, int ReviewedCount, int CorrectCount, int IncorrectCount,
    IReadOnlyList<LeitnerBoxProgressDto> Boxes, IReadOnlyList<LeitnerCardDto> Cards);

public sealed record SubmitLeitnerReviewRequest(Guid LanguagePairId, int? ExpectedReviewCount, bool? WasCorrect);

public sealed record LeitnerReviewResultDto(int LeitnerBox, int ReviewCount, DateTime NextReviewAtUtc);

public interface ILeitnerReviewService
{
    Task<LeitnerDeckDto> GetDeckAsync(Guid languagePairId, CancellationToken cancellationToken = default);
    Task<LeitnerReviewResultDto> SubmitAsync(Guid userMeaningId, SubmitLeitnerReviewRequest request,
        CancellationToken cancellationToken = default);
}
