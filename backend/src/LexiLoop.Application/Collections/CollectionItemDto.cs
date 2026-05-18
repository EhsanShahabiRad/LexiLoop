using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Application.Collections;

public sealed record CollectionItemDto(
    Guid Id,
    Guid CollectionId,
    Guid UserMeaningId,
    Guid MeaningId,
    Guid WordId,
    string WordText,
    string NormalizedWordText,
    string MeaningText,
    string NormalizedMeaning,
    LearningStatus LearningStatus,
    DateTime AddedAtUtc);
