namespace LexiLoop.Application.UserVocabulary;

public interface IUserVocabularyService
{
    Task<UserMeaningDto> SaveMeaningAsync(
        SaveUserMeaningRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserMeaningDto>> GetSavedMeaningsAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default);

    Task RemoveMeaningAsync(
        Guid userMeaningId,
        CancellationToken cancellationToken = default);
}
