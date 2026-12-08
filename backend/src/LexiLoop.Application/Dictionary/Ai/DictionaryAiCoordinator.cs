using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed partial class DictionaryAiCoordinator(
    IDictionaryAiRuntimeStore runtime,
    IDictionaryResolutionStore canonical,
    IDictionaryAiQueryResolutionProvider query,
    IDictionaryAiSenseInventoryProvider senses,
    IDictionaryAiTranslationCompletionProvider translations,
    IDictionaryAiGrammarProvider grammar,
    IDictionaryAiLexicalRelationsProvider relations,
    IDictionaryAiPronunciationProvider pronunciation,
    IDateTimeProvider clock,
    DictionaryAiRuntimePolicy policy,
    DictionaryAiIdentityCoordinator? identityCoordinator = null) : IDictionaryAiResolutionFallback, IDictionaryAiEnrichmentService, IDictionaryQueryOperations, IDictionaryQueryProcessor, IDictionaryQueryObservers, IDictionaryDetailsService
{
    public async Task<DictionaryResolutionResultDto> ResolveAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken)
    {
        if (Enabled)
            return await new DictionaryResolutionService(canonical, clock, new(256, "de-verb-v1"), operations: this)
                .ResolveAsync(request, cancellationToken);
        if (!policy.Enabled)
        {
            return DictionaryResolutionResultDto.Empty(request, "not_found");
        }

        if (policy.ProtocolVersion == "v2")
        {
            return await (identityCoordinator ?? throw new DictionaryAiProviderException("identity_runtime_required"))
                .ResolveAsync(request, cancellationToken);
        }
        if (policy.ProtocolVersion != "v1") throw new DictionaryAiProviderException("unsupported_schema");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var deadline = clock.UtcNow.AddSeconds(60);
        DictionaryAiStageWork? discovery = null;
        var failure = "provider_unavailable";
        IReadOnlyList<DictionaryAiQueryResolutionCandidate> expected = [];
        try
        {
            EnsurePilot(request);
            var hit = await ReadAsync(request, timeout.Token);
            if (hit.Matches.Count > 0)
            {
                return hit;
            }

            var candidates = await runtime.DiscoverAsync(request, timeout.Token);
            if (candidates.Count == 0)
            {
                while (discovery is null)
                {
                    discovery = await runtime.AcquireAsync(request, null, "query_resolution", deadline, timeout.Token);
                    if (discovery is not null)
                    {
                        break;
                    }

                    hit = await ReadAsync(request, timeout.Token);
                    if (hit.Matches.Count > 0)
                    {
                        return hit;
                    }

                    await Task.Delay(100, timeout.Token);
                }

                if (discovery.Request is DictionaryAiStageSatisfied)
                {
                    candidates = await runtime.DiscoverAsync(request, timeout.Token);
                }
                else
                {
                    if (await runtime.GetPermitAsync(discovery.Scope, timeout.Token) is null)
                    {
                        throw new DictionaryAiProviderException("work_not_owned");
                    }

                    var result = await query.ResolveAsync((DictionaryAiQueryResolutionRequest)discovery.Request, timeout.Token);
                    DictionaryAiRuntimeValidation.Validate(discovery, result);
                    candidates = result.Data!.Candidates;
                    if (candidates.Any(candidate => candidate.PartOfSpeechCode != "verb"))
                    {
                        throw new DictionaryAiProviderException("unsupported_profile");
                    }

                    await runtime.CommitAsync(discovery, result, timeout.Token);
                }
            }

            expected = candidates;
            if (candidates.Any(candidate => candidate.PartOfSpeechCode != "verb"))
            {
                throw new DictionaryAiProviderException("unsupported_profile");
            }

            foreach (var candidate in candidates)
            {
                await ExecuteStageAsync(request, candidate, "sense_inventory", deadline, timeout.Token);
                await ExecuteStageAsync(request, candidate, "translation_completion", deadline, timeout.Token);
            }

            var committed = await ReadAsync(request, timeout.Token);
            failure = Covers(committed, expected) ? string.Empty : "provider_unavailable";
            return Covers(committed, expected) ? committed : DictionaryResolutionResultDto.Empty(request, "unavailable");
        }
        catch (DictionaryAiProviderException exception)
        {
            failure = exception.ReasonCode;
            return await ExistingOrFailureAsync(request, exception.ReasonCode switch
            {
                "not_found" => "not_found",
                "invalid_input" => "invalid_input",
                _ => "unavailable"
            }, cancellationToken, expected, deadline);
        }
        catch (DictionaryAiContractException)
        {
            failure = "invalid_candidate";
            return await ExistingOrFailureAsync(request, "unavailable", cancellationToken, expected, deadline);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            failure = "deadline_exceeded";
            return DictionaryResolutionResultDto.Empty(request, "unavailable");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            failure = "cancelled";
            throw;
        }
        finally
        {
            if (discovery is not null)
            {
                await FinishSafelyAsync(discovery, string.IsNullOrEmpty(failure) ? null : failure);
            }
        }
    }

    public async Task EnrichAsync(DictionaryResolutionRequest request, CancellationToken cancellationToken = default)
    {
        if (Enabled)
        {
            var started = await StartAsync(request, clock.UtcNow, cancellationToken);
            if (started.OperationId is null || started.Progress?.SupportedCoreState != "ready")
                throw new DictionaryAiProviderException("core_required");
            await RequestOptionalAsync(started.OperationId.Value,
                ["grammar_morphology", "lexical_relations", "pronunciation"], cancellationToken);
            return;
        }
        if (!policy.Enabled)
        {
            throw new DictionaryAiProviderException("provider_disabled");
        }

        if (policy.ProtocolVersion == "v2")
        {
            await (identityCoordinator ?? throw new DictionaryAiProviderException("identity_runtime_required"))
                .EnrichAsync(request, cancellationToken);
            return;
        }
        if (policy.ProtocolVersion != "v1") throw new DictionaryAiProviderException("unsupported_schema");

        EnsurePilot(request);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        var deadline = clock.UtcNow.AddSeconds(180);
        var hit = await ReadAsync(request, timeout.Token);
        if (hit.Matches.Count == 0)
        {
            throw new DictionaryAiProviderException("core_required");
        }

        var candidates = await runtime.DiscoverAsync(request, timeout.Token);
        foreach (var candidate in candidates.Where(candidate => candidate.PartOfSpeechCode == "verb"))
        {
            foreach (var stage in new[] { "grammar_morphology", "lexical_relations", "pronunciation" })
            {
                await ExecuteStageAsync(request, candidate, stage, deadline, timeout.Token);
            }
        }
    }

    private async Task ExecuteStageAsync(DictionaryResolutionRequest request,
        DictionaryAiQueryResolutionCandidate candidate, string stage, DateTime deadline, CancellationToken token)
    {
        DictionaryAiStageWork? work = null;
        while (work is null)
        {
            if (clock.UtcNow >= deadline)
            {
                throw new DictionaryAiProviderException("deadline_exceeded");
            }

            work = await runtime.AcquireAsync(request, candidate, stage, deadline, token);
            if (work is null)
            {
                await Task.Delay(100, token);
            }
        }

        var failure = "provider_unavailable";
        try
        {
            if (work.Request is DictionaryAiStageSatisfied)
            {
                failure = string.Empty;
                return;
            }

            if (await runtime.GetPermitAsync(work.Scope, token) is null)
            {
                throw new DictionaryAiProviderException("work_not_owned");
            }

            var stageProvider = stage switch
            {
                "sense_inventory" => (object)senses,
                "translation_completion" => translations,
                "grammar_morphology" => grammar,
                "lexical_relations" => relations,
                "pronunciation" => pronunciation,
                _ => throw new DictionaryAiProviderException("unsupported_stage")
            };
            object result = stageProvider is IDictionaryAiReviewProvider reviewProvider
                ? await DictionaryCorrectionExecution.UnwrapAsync(work,
                    await reviewProvider.ExecuteForReviewAsync(work, token), runtime, token)
                : work.Request switch
            {
                DictionaryAiSenseInventoryRequest context => await senses.ReviewAsync(context, token),
                DictionaryAiTranslationCompletionRequest context => await translations.CompleteAsync(context, token),
                DictionaryAiGrammarRequest context => await grammar.EnrichAsync(context, token),
                DictionaryAiLexicalRelationsRequest context => await relations.EnrichAsync(context, token),
                DictionaryAiPronunciationRequest context => await pronunciation.EnrichAsync(context, token),
                _ => throw new DictionaryAiProviderException("unsupported_stage")
            };
            DictionaryAiRuntimeValidation.Validate(work, result);
            await runtime.CommitAsync(work, result, token);
            failure = string.Empty;
        }
        catch (DictionaryAiProviderException exception)
        {
            failure = exception.ReasonCode;
            throw;
        }
        catch (DictionaryAiContractException)
        {
            failure = "invalid_candidate";
            throw;
        }
        catch (OperationCanceledException)
        {
            failure = clock.UtcNow >= deadline ? "deadline_exceeded" : "cancelled";
            throw;
        }
        finally
        {
            await FinishSafelyAsync(work, string.IsNullOrEmpty(failure) ? null : failure);
        }
    }

    private async Task<DictionaryResolutionResultDto> ReadAsync(DictionaryResolutionRequest request, CancellationToken token)
    {
        var matches = await canonical.FindAsync(new(request.Text, request.QueryLanguage, request.LearningLanguage,
            request.ReferenceLanguage, "de-verb-v1", clock.UtcNow), token);
        return new(request.Text, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
            matches.Count == 0 ? "not_found" : "resolved", matches);
    }

    private async Task<DictionaryResolutionResultDto> ExistingOrFailureAsync(
        DictionaryResolutionRequest request, string status, CancellationToken token,
        IReadOnlyList<DictionaryAiQueryResolutionCandidate> expected, DateTime deadline)
    {
        var remaining = deadline - clock.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return DictionaryResolutionResultDto.Empty(request, status);
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
        bounded.CancelAfter(remaining < TimeSpan.FromSeconds(1) ? remaining : TimeSpan.FromSeconds(1));
        try
        {
            var current = await ReadAsync(request, bounded.Token);
            return Covers(current, expected) ? current : DictionaryResolutionResultDto.Empty(request, status);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return DictionaryResolutionResultDto.Empty(request, status);
        }
    }

    private async Task FinishSafelyAsync(DictionaryAiStageWork work, string? failure)
    {
        if (work.Request is DictionaryAiStageSatisfied)
        {
            return;
        }

        var remaining = work.Permit.DeadlineUtc - clock.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return;
        }

        using var bounded = new CancellationTokenSource(remaining < TimeSpan.FromSeconds(1) ? remaining : TimeSpan.FromSeconds(1));
        try
        {
            await runtime.FinishAsync(work, failure, bounded.Token);
        }
        catch (Exception)
        {
        }
    }

    private static bool Covers(DictionaryResolutionResultDto result, IReadOnlyList<DictionaryAiQueryResolutionCandidate> expected) =>
        result.Matches.Count > 0 && expected.All(candidate => result.Matches.Any(match =>
            match.Word.Text == Word.Normalize(candidate.Lemma) && match.Lexeme.PartOfSpeechCode == candidate.PartOfSpeechCode
            && match.Lexeme.EntryKind == candidate.EntryKind));

    private static void EnsurePilot(DictionaryResolutionRequest request)
    {
        if (request is null || request.Text is not { Length: > 0 and <= 256 }
            || request.Text.Any(char.IsControl) || request.LearningLanguage != "de"
            || request.ReferenceLanguage != "en" || request.QueryLanguage is not ("de" or "en"))
        {
            throw new DictionaryAiProviderException("unsupported_profile");
        }
    }
}

public sealed record DictionaryAiStageSatisfied;
