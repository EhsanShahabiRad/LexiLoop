using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiCoordinatorTests
{
    [Fact]
    public async Task Disabled_runtime_never_touches_claims_or_providers()
    {
        using var provider = new OpenAiDictionaryTestRig();
        var store = new PoisonRuntime();
        var canonical = new Canonical([]);
        var coordinator = new DictionaryAiCoordinator(store, canonical, provider.Provider, provider.Provider,
            provider.Provider, provider.Provider, provider.Provider, provider.Provider, new Clock(), new());
        var result = await coordinator.ResolveAsync(new("gehen", "de", "de", "en"), default);
        Assert.Equal("not_found", result.Status);
        Assert.Equal(0, canonical.Calls);
        Assert.Empty(provider.Calls);
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            coordinator.EnrichAsync(new("gehen", "de", "de", "en")));
        Assert.Equal("provider_disabled", failure.ReasonCode);
    }

    [Fact]
    public async Task Existing_canonical_hit_never_invokes_fallback()
    {
        var canonical = new Canonical([Match()]);
        var fallback = new Fallback();
        var service = new DictionaryResolutionService(canonical, new Clock(), new(256, "de-verb-v1"), fallback);
        Assert.Equal("resolved", (await service.ResolveAsync(new("gehen", "de", "de", "en"))).Status);
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task Invalid_input_is_rejected_before_canonical_or_fallback()
    {
        var canonical = new Canonical([]);
        var fallback = new Fallback();
        var service = new DictionaryResolutionService(canonical, new Clock(), new(256, "de-verb-v1"), fallback);
        Assert.Equal("invalid_input", (await service.ResolveAsync(new("", "de", "de", "en"))).Status);
        Assert.Equal(0, canonical.Calls);
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task Canonical_miss_passes_normalized_roles_and_preserves_safe_failure_status()
    {
        var fallback = new Fallback();
        var service = new DictionaryResolutionService(new Canonical([]), new Clock(), new(256, "de-verb-v1"), fallback);
        var result = await service.ResolveAsync(new(" gehen ", " DE ", " DE ", " EN "));
        Assert.Equal("unavailable", result.Status);
        Assert.Equal(new("gehen", "de", "de", "en"), fallback.Last);
        Assert.Equal(1, fallback.Calls);
    }

    [Fact]
    public async Task Fallback_cannot_return_cross_language_or_unusable_data()
    {
        var bad = Match() with { Word = Match().Word with { LanguageCode = "en" } };
        var fallback = new Fallback { Matches = [bad] };
        var service = new DictionaryResolutionService(new Canonical([]), new Clock(), new(256, "de-verb-v1"), fallback);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ResolveAsync(new("gehen", "de", "de", "en")));
    }

    private static DictionaryResolutionMatchDto Match()
    {
        var translation = new SenseTranslationDto(Guid.NewGuid(), "en", "go", "go", null, null, 0, false);
        return new("headword", "gehen", [], new(Guid.NewGuid(), "gehen", "gehen", "de"),
            new(Guid.NewGuid(), Guid.NewGuid(), "verb", "Verb", "word", null, 0,
                [new(Guid.NewGuid(), "sich bewegen", null, null, null, 0, [translation], [])], [], [], [], [], [], []));
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }

    private sealed class Canonical(IReadOnlyList<DictionaryResolutionMatchDto> matches) : IDictionaryResolutionStore
    {
        internal int Calls;
        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(DictionaryResolutionQuery query, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(matches);
        }
    }

    private sealed class Fallback : IDictionaryAiResolutionFallback
    {
        internal int Calls;
        internal DictionaryResolutionRequest? Last;
        internal IReadOnlyList<DictionaryResolutionMatchDto> Matches = [];
        public Task<DictionaryResolutionResultDto> ResolveAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            Last = request;
            return Task.FromResult(new DictionaryResolutionResultDto(request.Text, request.QueryLanguage, request.LearningLanguage,
                request.ReferenceLanguage, Matches.Count == 0 ? "unavailable" : "resolved", Matches));
        }
    }

    private sealed class PoisonRuntime : IDictionaryAiRuntimeStore
    {
        public Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException();
        public Task<DictionaryAiStageWork?> AcquireAsync(DictionaryResolutionRequest request, DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadlineUtc, CancellationToken cancellationToken) => throw new InvalidOperationException();
        public Task CommitAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken) => throw new InvalidOperationException();
        public Task FinishAsync(DictionaryAiStageWork work, string? failureCode, CancellationToken cancellationToken) => throw new InvalidOperationException();
        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
    }
}
