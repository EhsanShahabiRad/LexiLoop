namespace LexiLoop.Application.Dictionary.Ai;

public interface IDictionaryAiQueryResolutionProvider
{
    Task<DictionaryAiQueryResolutionResult> ResolveAsync(
        DictionaryAiQueryResolutionRequest request,
        CancellationToken cancellationToken = default);
}
