namespace LexiLoop.Application.UserLanguagePairs;

public interface IUserLanguagePairService
{
    Task<IReadOnlyList<UserLanguagePairDto>> GetLanguagePairsAsync(CancellationToken cancellationToken = default);

    Task<UserLanguagePairDto?> SetPreferredLanguagePairAsync(
        Guid languagePairId,
        CancellationToken cancellationToken = default);

    Task<UserLanguagePairDto> CreateLanguagePairAsync(
        CreateUserLanguagePairRequest request,
        CancellationToken cancellationToken = default);
}
