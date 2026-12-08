namespace LexiLoop.Application.Dictionary.Ai;

public sealed partial class DictionaryAiCoordinator
{
    private IDictionaryDetailsService Details => runtime as IDictionaryDetailsService
        ?? throw new DictionaryAiProviderException("provider_disabled");
    public Task<DictionaryDetailsResult> RequestDetailsAsync(DictionaryDetailsRequest request, CancellationToken token) =>
        Details.RequestDetailsAsync(request, token);
    public Task<DictionaryDetailsResult> ReadDetailsAsync(Guid requestId, CancellationToken token) =>
        Details.ReadDetailsAsync(requestId, token);
    public Task<DictionaryQueryStartResult> ContinueCoreAsync(DictionaryCoreContinuationRequest request, CancellationToken token) =>
        Details.ContinueCoreAsync(request, token);

    public IDisposable? TryObserve() => (runtime as IDictionaryQueryObservers)?.TryObserve();

    public bool Enabled => runtime is IDictionaryQueryOperationStore { Enabled: true };

    private IDictionaryQueryOperationStore QueryStore =>
        runtime as IDictionaryQueryOperationStore ?? throw new DictionaryAiProviderException("provider_disabled");

    public Task<DictionaryQueryStartResult> StartAsync(DictionaryResolutionRequest request,
        DateTime requestedAtUtc, CancellationToken cancellationToken) =>
        QueryStore.StartAsync(request, requestedAtUtc, cancellationToken);

    public Task<DictionaryQueryReadResult> ReadAsync(Guid operationId,
        DictionaryQueryResultCursor? cursor, CancellationToken cancellationToken) =>
        QueryStore.ReadAsync(operationId, cursor, cancellationToken);

    public Task RequestOptionalAsync(Guid operationId, IReadOnlyList<string> stages, CancellationToken token) =>
        QueryStore.RequestOptionalAsync(operationId, stages, token);

    public Task CancelAsync(Guid operationId, CancellationToken token) => QueryStore.CancelAsync(operationId, token);

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        if (!Enabled) return false;
        var work = await QueryStore.AcquireQueryJobAsync(cancellationToken);
        if (work is null) return false;
        string? failure = "provider_unavailable";
        try
        {
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var remaining = work.Permit.DeadlineUtc - clock.UtcNow;
            if (remaining <= TimeSpan.Zero) throw new DictionaryAiProviderException("deadline_exceeded");
            bounded.CancelAfter(remaining);
            object result;
            if (DictionaryLazyContract.IsLazy(work.Scope.SchemaVersion))
            {
                if (query is not IDictionaryLazyProvider lazy) throw new DictionaryAiProviderException("unsupported_schema");
                result = await lazy.ExecuteLazyAsync(work, bounded.Token);
                if (result is DictionaryAiStageOutcome outcome)
                    result = await DictionaryCorrectionExecution.UnwrapAsync(work,outcome,runtime,bounded.Token);
            }
            else if (work.Request is DictionaryQueryDiscoveryRequest page)
            {
                if (query is not IDictionaryQueryDiscoveryProvider discovery)
                    throw new DictionaryAiProviderException("unsupported_schema");
                result = await discovery.DiscoverPageAsync(page, bounded.Token);
            }
            else
            {
                var stageProvider = work.Scope.Stage switch
                {
                    "sense_inventory" => (object)senses,
                    "translation_completion" => translations,
                    "grammar_morphology" => grammar,
                    "lexical_relations" => relations,
                    "pronunciation" => pronunciation,
                    _ => throw new DictionaryAiProviderException("unsupported_stage")
                };
                result = stageProvider is IDictionaryAiReviewProvider review
                    ? await DictionaryCorrectionExecution.UnwrapAsync(work,
                        await review.ExecuteForReviewAsync(work, bounded.Token), runtime, bounded.Token)
                    : stageProvider is IDictionaryAiIdentityProvider identities
                        ? await identities.ExecuteAsync((DictionaryAiIdentityStageRequest)work.Request, bounded.Token)
                        : throw new DictionaryAiProviderException("identity_runtime_required");
            }
            await QueryStore.CommitQueryJobAsync(work, result, bounded.Token);
            failure = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            failure = "cancelled";
            throw;
        }
        catch (OperationCanceledException) { failure = "deadline_exceeded"; }
        catch (DictionaryAiContractException) { failure = "invalid_candidate"; }
        catch (DictionaryAiProviderException exception) { failure = QueryReason(exception.ReasonCode); }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await QueryStore.FinishQueryJobAsync(work, failure, cleanup.Token);
        }
        return true;
    }

    private static string QueryReason(string value) => value switch
    {
        "correction_required" or "component_blocked" or "correction_context_stale" => "pending_review",
        "revision_conflict" => "context_changed",
        "insufficient_confidence" or "not_found" => "no_supported_result",
        "invalid_stage_input" => "invalid_input",
        "no_supported_result" or "provider_refusal" or "context_changed" or "retention_capacity" or "non_advancing_page" or "not_query_bound" => value,
        "invalid_input" or "work_not_owned" or "ambiguous_canonical_identity" or "unsupported_identity" or "unsupported_profile"
            or "provider_suspended" or "persistence_unavailable" or "context_limit" or "deadline_exceeded"
            or "chain_budget_limit" or "job_cost_limit" or "run_cost_limit" or "usage_mismatch" => value,
        _ => "provider_unavailable"
    };
}
