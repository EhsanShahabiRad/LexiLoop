namespace LexiLoop.Application.Dictionary;

public interface IDictionaryLookupService
{
    Task<DictionaryLookupResultDto> LookupAsync(
        DictionaryLookupRequest request,
        CancellationToken cancellationToken = default);
}
