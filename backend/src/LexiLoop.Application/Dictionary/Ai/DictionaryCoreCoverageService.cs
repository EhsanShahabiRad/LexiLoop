using LexiLoop.Application.Common.Interfaces;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryCoreCoverageService(
    IDictionaryCoreCoverageStore store, IDictionaryAiRuntimeStore runtime,
    IDictionaryCoreCoverageProvider provider, IDateTimeProvider clock,
    DictionaryCoreCoveragePolicy policy,
    IDictionaryAiIdentityProvider? identityProvider = null) : IDictionaryCoreCoverageScheduler, IDictionaryCoreCoverageProcessor
{
    private readonly DictionaryCoreCoverageContract contract = new();

    public async Task ScheduleAsync(DictionaryResolutionRequest request,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken cancellationToken)
    {
        if (!policy.Enabled || request.LearningLanguage != "de" || request.ReferenceLanguage != "en")
        {
            return;
        }

        if (policy.ProtocolVersion is not ("v1" or "v2"))
            throw new DictionaryAiProviderException("unsupported_schema");
        var ids = matches.Where(match => match.Word.LanguageCode == "de" && match.Lexeme.PartOfSpeechCode == "verb")
            .Select(match => match.Lexeme.Id).Distinct().Take(16).ToArray();
        if (ids.Length > 0)
        {
            await store.EnqueueAsync(ids, cancellationToken);
        }
    }

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        if (!policy.Enabled)
        {
            return false;
        }

        if (policy.ProtocolVersion is not ("v1" or "v2"))
            throw new DictionaryAiProviderException("unsupported_schema");
        if (policy.ReviewIntervalMonths is < 1 or > 12)
        {
            throw new InvalidOperationException("The approved coverage review interval must be bounded.");
        }

        var deadline = clock.UtcNow.AddSeconds(180);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(TimeSpan.FromSeconds(180));
        DictionaryAiStageWork? work = null;
        string? failure = null;
        try
        {
            work = await store.AcquireNextAsync(deadline, bounded.Token);
            if (work is null)
            {
                return false;
            }

            var identityRequest = work.Request as DictionaryAiIdentityStageRequest;
            if (identityRequest is null) contract.ValidateRequest((DictionaryCoreCoverageRequest)work.Request);
            else new DictionaryAiIdentityContract().ValidateRequest(identityRequest);
            if (await runtime.GetPermitAsync(work.Scope, bounded.Token) is null)
            {
                throw new DictionaryAiProviderException("work_not_owned");
            }

            var selectedProvider = identityRequest is null ? (object)provider
                : identityProvider ?? throw new DictionaryAiProviderException("identity_runtime_required");
            var result = selectedProvider is IDictionaryAiReviewProvider reviewProvider
                ? (DictionaryCoreCoverageResult)await DictionaryCorrectionExecution.UnwrapAsync(work,
                    await reviewProvider.ExecuteForReviewAsync(work, bounded.Token), runtime, bounded.Token)
                : identityRequest is null
                    ? await provider.AssessAsync((DictionaryCoreCoverageRequest)work.Request, bounded.Token)
                    : (DictionaryCoreCoverageResult)await identityProvider!.ExecuteAsync(identityRequest, bounded.Token);
            if (identityRequest is null) contract.ValidateResult((DictionaryCoreCoverageRequest)work.Request, result);
            else new DictionaryAiIdentityContract().ValidateResult(identityRequest, result);
            if (result.Status != "completed")
            {
                throw new DictionaryAiProviderException("assessment_incomplete");
            }

            await store.CommitCoverageAsync(work, result, policy.ReviewIntervalMonths, bounded.Token);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            failure = "cancelled";
            throw;
        }
        catch (OperationCanceledException)
        {
            failure = "deadline_exceeded";
            return work is not null;
        }
        catch (DictionaryAiContractException exception)
        {
            failure = exception.ReasonCode;
            return work is not null;
        }
        catch (DictionaryAiProviderException exception)
        {
            failure = exception.ReasonCode;
            return work is not null;
        }
        catch (Exception)
        {
            failure = "assessment_failed";
            return work is not null;
        }
        finally
        {
            if (work is not null)
            {
                var remaining = deadline - clock.UtcNow;
                if (remaining > TimeSpan.Zero)
                {
                    using var cleanup = new CancellationTokenSource(remaining < TimeSpan.FromSeconds(1)
                        ? remaining : TimeSpan.FromSeconds(1));
                    try
                    {
                        await runtime.FinishAsync(work, failure, cleanup.Token);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }
}
