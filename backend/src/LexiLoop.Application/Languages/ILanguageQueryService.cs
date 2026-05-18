namespace LexiLoop.Application.Languages;

public interface ILanguageQueryService
{
    Task<IReadOnlyList<LanguageDto>> GetLanguagesAsync(CancellationToken cancellationToken = default);
}
