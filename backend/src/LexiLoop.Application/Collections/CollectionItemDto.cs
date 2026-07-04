using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Application.Collections;

public sealed record CollectionItemDto(
    Guid Id,
    Guid CollectionId,
    Guid UserMeaningId,
    Guid SenseTranslationId,
    Guid SenseId,
    Guid WordId,
    string WordText,
    string NormalizedWordText,
    string TranslationText,
    string NormalizedTranslationText,
    LearningStatus LearningStatus,
    DateTime AddedAtUtc);
