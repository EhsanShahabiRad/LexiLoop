using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryResolutionServiceTests
{
    private static DictionaryResolutionRequest Request => new("gehen", "de", "de", "en");

    [Fact]
    public async Task SharedOwnerOperationRereadsForTheCallersOriginalSurface()
    {
        var request = new DictionaryResolutionRequest("gehe", "de", "de", "en");
        var now = DateTime.UtcNow;
        var progress = new DictionaryQueryProgress(Guid.NewGuid(), "lexiloop-query-operation-v3", "geht",
            "de", "de", "en", "de-verb-v1", "closed", "exhausted", "ready",
            1, 1, 1, 1, 1, 0, 0, 0, 0, now, now, now.AddHours(1), now, now, now,
            null, null, null, null, new(0, 0, 0, 0, false), false);
        var operations = new Operations { Admission = "reused", ReadResult = new("page_ready", progress,
            [Match(new("geht", "de", "de", "en"))], null, null, null) };
        var canonical = new Canonical { Matches = [Match(request)] };
        var result = await Service(canonical, operations).ResolveAsync(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("gehe", Assert.Single(result.Matches).MatchedText);
        Assert.Equal(1, canonical.Reads);
        Assert.Equal(1, operations.Reads);
        Assert.Equal(0, operations.Cancellations);
    }

    [Theory]
    [InlineData("admitted")]
    [InlineData("reused")]
    [InlineData("not_admitted")]
    public async Task UsableCanonicalHitReturnsWithoutWaitingForBackgroundCompletion(string admission)
    {
        var operations = new Operations { Admission = admission, Matches = [Match(Request)] };
        var canonical = new Canonical();
        var result = await Service(canonical, operations).ResolveAsync(Request);
        Assert.Equal("resolved", result.Status);
        Assert.Single(result.Matches);
        Assert.Equal(1, operations.Starts);
        Assert.Equal(0, operations.Reads);
        Assert.Equal(0, canonical.Reads);
        Assert.Equal(0, operations.Observers);
    }

    [Fact]
    public async Task PendingWithoutUsableResultIsUnavailableNotNotFound()
    {
        var operations = new Operations();
        var result = await Service(new Canonical(), operations).ResolveAsync(Request);
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Matches);
        Assert.Equal(1, operations.Reads);
        Assert.Equal(0, operations.Cancellations);
    }

    [Fact]
    public async Task CancelledCallerDoesNotCancelTheSharedOperation()
    {
        var operations = new Operations { BlockReads = true };
        using var cancel = new CancellationTokenSource();
        var response = Service(new Canonical(), operations).ResolveAsync(Request, cancel.Token);
        await operations.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        Assert.Equal(0, operations.Cancellations);
        Assert.Equal(0, operations.Observers);
    }

    [Fact]
    public async Task TenWaitingObserversDoNotCreateAnUnboundedRequestQueue()
    {
        var operations = new Operations { BlockReads = true };
        using var cancel = new CancellationTokenSource();
        var waiting = Enumerable.Range(0, 10)
            .Select(_ => Service(new Canonical(), operations).ResolveAsync(Request, cancel.Token)).ToArray();
        Assert.Equal(10, operations.Observers);
        var rejected = await Service(new Canonical(), operations).ResolveAsync(Request);
        Assert.Equal("unavailable", rejected.Status);
        Assert.Equal(10, operations.Starts);
        cancel.Cancel();
        foreach (var response in waiting)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        Assert.Equal(0, operations.Observers);
        Assert.Equal(0, operations.Cancellations);
    }

    [Fact]
    public async Task AdmissionFailurePreservesReadableCanonicalFallback()
    {
        var operations = new Operations { FailAdmission = true };
        var canonical = new Canonical { Matches = [Match(Request)] };
        var result = await Service(canonical, operations).ResolveAsync(Request);
        Assert.Equal("resolved", result.Status);
        Assert.Single(result.Matches);
        Assert.Equal(1, canonical.Reads);
    }

    [Fact]
    public async Task OtherSupportedLanguagePairsRemainCanonicalAndDoNotEnterThePilot()
    {
        var request = new DictionaryResolutionRequest("aller", "fr", "fr", "en");
        var operations = new Operations();
        var result = await Service(new Canonical { Matches = [Match(request)] }, operations).ResolveAsync(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0, operations.Starts);
    }

    [Fact]
    public async Task DisabledOperationsKeepTheExistingCanonicalOnlyMissBehavior()
    {
        var operations = new Operations { Enabled = false };
        var result = await Service(new Canonical(), operations).ResolveAsync(Request);
        Assert.Equal("not_found", result.Status);
        Assert.Equal(0, operations.Starts);
    }

    private static DictionaryResolutionService Service(Canonical canonical, Operations operations) =>
        new(canonical, new Clock(), new(256, "de-verb-v1"), operations: operations);

    private static DictionaryResolutionMatchDto Match(DictionaryResolutionRequest request) =>
        new(request.QueryLanguage == request.ReferenceLanguage ? "reference_translation" : "headword",
            request.Text, [], new(Guid.NewGuid(), request.Text, request.Text, request.LearningLanguage),
            new(Guid.NewGuid(), Guid.NewGuid(), "verb", "Verb", "word", null, 0,
                [new(Guid.NewGuid(), "eine Bedeutung", null, null, null, 0,
                    [new(Guid.NewGuid(), request.ReferenceLanguage, "go", "go", null, null, 0, false)], [])],
                [], [], [], [], [], []));

    private sealed class Clock : IDateTimeProvider { public DateTime UtcNow => DateTime.UtcNow; }

    private sealed class Canonical : IDictionaryResolutionStore
    {
        internal IReadOnlyList<DictionaryResolutionMatchDto> Matches = [];
        internal int Reads;
        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(DictionaryResolutionQuery query,
            CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(Matches);
        }
    }

    private sealed class Operations : IDictionaryQueryOperations, IDictionaryQueryObservers
    {
        public bool Enabled { get; init; } = true;
        internal string Admission = "admitted";
        internal IReadOnlyList<DictionaryResolutionMatchDto> Matches = [];
        internal bool BlockReads;
        internal bool FailAdmission;
        internal DictionaryQueryReadResult? ReadResult;
        internal int Starts;
        internal int Reads;
        internal int Cancellations;
        internal int Observers;
        internal TaskCompletionSource ReadEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IDisposable? TryObserve()
        {
            if (Interlocked.Increment(ref Observers) <= 10) return new Observer(this);
            Interlocked.Decrement(ref Observers);
            return null;
        }

        private sealed class Observer(Operations owner) : IDisposable
        {
            public void Dispose() => Interlocked.Decrement(ref owner.Observers);
        }

        public Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request,
            DateTime requestedAtUtc, CancellationToken cancellationToken)
        {
            Starts++;
            if (FailAdmission) throw new DictionaryResolutionUnavailableException();
            return Task.FromResult(new DictionaryQueryStartResult("lexiloop-query-operation-v3", Admission,
                Guid.NewGuid(), Matches, null, null));
        }

        public async Task<DictionaryQueryReadResult> ReadAsync(Guid operationId, DictionaryQueryResultCursor? cursor,
            CancellationToken cancellationToken)
        {
            Reads++;
            ReadEntered.TrySetResult();
            if (BlockReads) await released.Task.WaitAsync(cancellationToken);
            return ReadResult ?? new("unavailable", null, [], null, null, "provider_unavailable");
        }

        public Task RequestOptionalAsync(Guid operationId, IReadOnlyList<string> stages, CancellationToken token) =>
            throw new InvalidOperationException("Search must never request optional work.");

        public Task CancelAsync(Guid operationId, CancellationToken token)
        {
            Cancellations++;
            return Task.CompletedTask;
        }
    }
}
