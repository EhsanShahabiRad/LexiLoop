namespace LexiLoop.Application.Dictionary;

public interface ITranslationProvider
{
    Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default);
}
