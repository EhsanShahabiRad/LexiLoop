namespace LexiLoop.Application.UserVocabulary;

public sealed record SaveUserMeaningRequest(
    Guid LanguagePairId,
    Guid SenseTranslationId,
    Guid? CollectionId = null);
