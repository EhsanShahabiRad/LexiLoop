using LexiLoop.Domain.Models.Learning;

namespace LexiLoop.Application.UserVocabulary;

public sealed record UserMeaningDto(
    Guid Id,
    Guid LanguagePairId,
    Guid MeaningId,
    Guid WordId,
    string WordText,
    string NormalizedWordText,
    string MeaningText,
    string NormalizedMeaning,
    string SourceLanguageCode,
    string TargetLanguageCode,
    Guid PartOfSpeechId,
    string PartOfSpeechCode,
    string PartOfSpeechName,
    LearningStatus LearningStatus,
    int ReviewCount,
    int CorrectCount,
    int IncorrectCount,
    DateTime? LastReviewedAtUtc,
    DateTime? NextReviewAtUtc,
    DateTime AddedAtUtc,
    DateTime UpdatedAtUtc);
