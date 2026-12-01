using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiIdentityCoordinator(
    IDictionaryAiRuntimeStore runtime,
    IDictionaryResolutionStore canonical,
    IDictionaryAiIdentityRuntimeStore identities,
    IDictionaryAiIdentityProvider provider,
    IDateTimeProvider clock,
    DictionaryAiRuntimePolicy policy) : IDictionaryAiResolutionFallback, IDictionaryAiEnrichmentService
{
    public async Task<DictionaryResolutionResultDto> ResolveAsync(
        DictionaryResolutionRequest request, CancellationToken cancellationToken)
    {
        if (!policy.Enabled)
        {
            return DictionaryResolutionResultDto.Empty(request, "not_found");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var deadline = clock.UtcNow.AddSeconds(60);
        DictionaryAiStageWork? discovery = null;
        var failure = "provider_unavailable";
        IReadOnlyList<DictionaryAiIdentityCandidate> expected = [];
        try
        {
            EnsurePilot(request);
            var hit = await ReadAsync(request, timeout.Token);
            if (hit.Matches.Count > 0)
            {
                return hit;
            }

            var candidates = await identities.DiscoverIdentityAsync(request, timeout.Token);
            if (candidates.Any(candidate => candidate.PartOfSpeechCode == "verb" && candidate.LexicalIdentity is null))
                throw new DictionaryAiProviderException("unsupported_identity");
            if (candidates.Count == 0 || candidates.Any(candidate => candidate.MatchType == "headword"
                && candidate.LexicalIdentity?.VariantCode is "separable_prefix_stress" or "inseparable_stem_stress"))
            {
                while (discovery is null)
                {
                    if (await identities.IdentityCoreReadyAsync(request, timeout.Token))
                    {
                        hit = await ReadAsync(request, timeout.Token);
                        if (Covers(hit, await identities.DiscoverIdentityAsync(request, timeout.Token))) return hit;
                    }
                    discovery = await identities.AcquireIdentityAsync(request, null, "query_resolution", deadline, timeout.Token);
                    if (discovery is not null)
                    {
                        break;
                    }

                    await Task.Delay(250, timeout.Token);
                }

                if (discovery.Request is DictionaryAiStageSatisfied)
                {
                    candidates = await identities.DiscoverIdentityAsync(request, timeout.Token);
                }
                else
                {
                    if (await runtime.GetPermitAsync(discovery.Scope, timeout.Token) is null)
                    {
                        throw new DictionaryAiProviderException("work_not_owned");
                    }

                    var result = await provider.ResolveAsync((DictionaryAiIdentityQueryRequest)discovery.Request, timeout.Token);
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
        if (!policy.Enabled)
        {
            throw new DictionaryAiProviderException("provider_disabled");
        }

        EnsurePilot(request);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        var deadline = clock.UtcNow.AddSeconds(180);
        var hit = await ReadAsync(request, timeout.Token);
        if (hit.Matches.Count == 0)
        {
            throw new DictionaryAiProviderException("core_required");
        }

        var candidates = await identities.DiscoverIdentityAsync(request, timeout.Token);
        foreach (var candidate in candidates.Where(candidate => candidate.PartOfSpeechCode == "verb"))
        {
            foreach (var stage in new[] { "grammar_morphology", "lexical_relations", "pronunciation" })
            {
                await ExecuteStageAsync(request, candidate, stage, deadline, timeout.Token);
            }
        }
    }

    private async Task ExecuteStageAsync(DictionaryResolutionRequest request,
        DictionaryAiIdentityCandidate candidate, string stage, DateTime deadline, CancellationToken token)
    {
        DictionaryAiStageWork? work = null;
        while (work is null)
        {
            if (clock.UtcNow >= deadline)
            {
                throw new DictionaryAiProviderException("deadline_exceeded");
            }

            work = await identities.AcquireIdentityAsync(request, candidate, stage, deadline, token);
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

            var context = work.Request as DictionaryAiIdentityStageRequest
                ?? throw new DictionaryAiProviderException("invalid_stage_request");
            var result = provider is IDictionaryAiReviewProvider reviewProvider
                ? await DictionaryCorrectionExecution.UnwrapAsync(work,
                    await reviewProvider.ExecuteForReviewAsync(work, token), runtime, token)
                : await provider.ExecuteAsync(context, token);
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
        IReadOnlyList<DictionaryAiIdentityCandidate> expected, DateTime deadline)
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

    private bool Covers(DictionaryResolutionResultDto result, IReadOnlyList<DictionaryAiIdentityCandidate> expected) =>
        result.Matches.Count > 0 && expected.All(candidate => result.Matches.Any(match =>
            match.Lexeme.Id == identities.IdentityOwnerId(candidate)
            && match.Word.Text == Word.Normalize(candidate.Lemma)
            && match.Lexeme.PartOfSpeechCode == candidate.PartOfSpeechCode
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

