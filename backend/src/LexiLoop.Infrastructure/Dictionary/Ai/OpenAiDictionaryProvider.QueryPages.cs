using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider : IDictionaryQueryDiscoveryProvider
{
    private readonly DictionaryQueryDiscoveryContract discoveryPages = new();

    public Task<DictionaryQueryDiscoveryResult> DiscoverPageAsync(DictionaryQueryDiscoveryRequest request,
        CancellationToken cancellationToken = default)
    {
        discoveryPages.ValidateRequest(request);
        return ExecuteAsync<DictionaryQueryDiscoveryResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage, null),
            payload => discoveryPages.ReadResponse(request, payload), cancellationToken);
    }
}
