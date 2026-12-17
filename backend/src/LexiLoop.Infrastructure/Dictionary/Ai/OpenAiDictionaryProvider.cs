using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider :
    IDictionaryAiQueryResolutionProvider, IDictionaryAiSenseInventoryProvider,
    IDictionaryAiTranslationCompletionProvider, IDictionaryAiGrammarProvider,
    IDictionaryAiLexicalRelationsProvider, IDictionaryAiPronunciationProvider,
    IDictionaryAiProviderSession, IDictionaryCoreCoverageProvider, IDictionaryAiIdentityProvider, IDictionaryAiReviewProvider
{
    private static readonly DiagnosticListener Diagnostics = new("LexiLoop.OpenAiDictionary");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly OpenAiDictionaryModels models;
    private readonly OpenAiDictionaryTransport transport;
    private readonly OpenAiDictionaryCallLimiter limiter;
    private readonly IDictionaryAiWorkAuthorizer[] authorizers;
    private readonly bool enabled;
    private readonly bool enforceCostLimits;
    private readonly ILogger<OpenAiDictionaryProvider>? logger;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim operation = new(1, 1);
    private OpenAiDictionaryBudget budget = new();
    private readonly OpenAiDictionaryRunBudget? runBudget;
    private readonly List<DictionaryAiProviderUsage> usage = [];
    private readonly DictionaryAiQueryResolutionContract query = new(new(256, 256, 16, 32768),
        OpenAiDictionaryPolicy.Languages, OpenAiDictionaryPolicy.PartsOfSpeech);
    private readonly DictionaryAiEnrichmentContract enrichment = new(new(4096, 64, 8, 256, 262144),
        OpenAiDictionaryPolicy.Languages, OpenAiDictionaryPolicy.PartsOfSpeech);
    private readonly DictionaryCoreCoverageContract coverage = new();
    private readonly DictionaryAiGrammarContract grammar = new(OpenAiDictionaryPolicy.ComponentLimits(),
        OpenAiDictionaryPolicy.Languages, OpenAiDictionaryPolicy.PartsOfSpeech);
    private readonly DictionaryAiLexicalRelationsContract relations = new(OpenAiDictionaryPolicy.ComponentLimits(),
        OpenAiDictionaryPolicy.Languages, OpenAiDictionaryPolicy.PartsOfSpeech);
    private readonly DictionaryAiPronunciationContract pronunciation = new(OpenAiDictionaryPolicy.ComponentLimits(),
        256, OpenAiDictionaryPolicy.IpaLetters, OpenAiDictionaryPolicy.Languages, OpenAiDictionaryPolicy.PartsOfSpeech);
    private (string Text, string Query, string Learning, string Reference, string Profile)? identity;
    private DateTime? deadline;
    private string? protocol;

    public OpenAiDictionaryProvider(
        OpenAiDictionaryTransport transport,
        OpenAiDictionaryCallLimiter limiter,
        IEnumerable<IDictionaryAiWorkAuthorizer> authorizers,
        bool enabled = false,
        TimeProvider? timeProvider = null,
        OpenAiDictionaryRunBudget? runBudget = null,
        bool enforceCostLimits = true,
        ILogger<OpenAiDictionaryProvider>? logger = null,
        OpenAiDictionaryModels? models = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentNullException.ThrowIfNull(authorizers);
        this.models = models ?? OpenAiDictionaryModels.Default;
        this.transport = transport;
        this.limiter = limiter;
        this.authorizers = authorizers.ToArray();
        this.enabled = enabled;
        this.enforceCostLimits = enforceCostLimits;
        this.logger = logger;
        budget = new(enforceCostLimits);
        clock = timeProvider ?? TimeProvider.System;
        this.runBudget = runBudget;
    }

    public IReadOnlyList<DictionaryAiProviderUsage> Usage
    {
        get
        {
            lock (usage)
            {
                return usage.ToArray();
            }
        }
    }

    public Task<DictionaryAiQueryResolutionResult> ResolveAsync(
        DictionaryAiQueryResolutionRequest request, CancellationToken cancellationToken = default)
    {
        query.ValidateRequest(request);
        return ExecuteAsync<DictionaryAiQueryResolutionResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage, null),
            payload => query.ReadResponse(request, payload), cancellationToken);
    }

    public Task<DictionaryAiSenseInventoryResult> ReviewAsync(
        DictionaryAiSenseInventoryRequest request, CancellationToken cancellationToken = default)
    {
        enrichment.ValidateRequest(request);
        RequireVerb(request.ExistingData.PartOfSpeechCode, request.ExistingData.Lemma);
        return ExecuteAsync<DictionaryAiSenseInventoryResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.LexemeRef),
            payload => enrichment.ReadSenseInventoryResponse(request, payload), cancellationToken);
    }

    public Task<DictionaryAiTranslationCompletionResult> CompleteAsync(
        DictionaryAiTranslationCompletionRequest request, CancellationToken cancellationToken = default)
    {
        enrichment.ValidateRequest(request);
        RequireVerb(request.ExistingData.PartOfSpeechCode, request.ExistingData.Lemma);
        return ExecuteAsync<DictionaryAiTranslationCompletionResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.LexemeRef),
            payload =>
            {
                var result = enrichment.ReadTranslationCompletionResponse(request, payload);
                if (result.Data?.NewTranslations.Any(item => item.TargetLookup is not null
                    && (item.TargetLookup.Forms.Count > 32 || item.TargetLookup.Lemma.Length > 256)) == true)
                {
                    throw OpenAiDictionaryPolicy.Reject("target_form_limit");
                }

                return result;
            }, cancellationToken);
    }

    public Task<DictionaryAiGrammarResult> EnrichAsync(
        DictionaryAiGrammarRequest request, CancellationToken cancellationToken = default)
    {
        grammar.ValidateRequest(request);
        RequireVerb(request.ExistingData.Lexeme.PartOfSpeechCode, request.ExistingData.Lexeme.Lemma);
        return ExecuteAsync<DictionaryAiGrammarResult>(request,
            ComponentScope(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.Lexeme),
            payload => grammar.ReadResponse(request, payload), cancellationToken);
    }

    public Task<DictionaryAiLexicalRelationsResult> EnrichAsync(
        DictionaryAiLexicalRelationsRequest request, CancellationToken cancellationToken = default)
    {
        relations.ValidateRequest(request);
        RequireVerb(request.ExistingData.Lexeme.PartOfSpeechCode, request.ExistingData.Lexeme.Lemma);
        return ExecuteAsync<DictionaryAiLexicalRelationsResult>(request,
            ComponentScope(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.Lexeme),
            payload => relations.ReadResponse(request, payload), cancellationToken);
    }

    public Task<DictionaryAiPronunciationResult> EnrichAsync(
        DictionaryAiPronunciationRequest request, CancellationToken cancellationToken = default)
    {
        pronunciation.ValidateRequest(request);
        RequireVerb(request.ExistingData.Lexeme.PartOfSpeechCode, request.ExistingData.Lexeme.Lemma);
        return ExecuteAsync<DictionaryAiPronunciationResult>(request,
            ComponentScope(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.Lexeme),
            payload => pronunciation.ReadResponse(request, payload), cancellationToken);
    }

    public Task<DictionaryCoreCoverageResult> AssessAsync(
        DictionaryCoreCoverageRequest request, CancellationToken cancellationToken = default)
    {
        coverage.ValidateRequest(request);
        return ExecuteAsync<DictionaryCoreCoverageResult>(request,
            new(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, request.LearningLanguage, request.ReferenceLanguage,
                request.ExistingData.LexemeRef),
            payload => coverage.ReadResponse(request, payload), cancellationToken);
    }

    private Task<TResult> ExecuteAsync<TResult>(
        object request, DictionaryAiWorkScope scope, Func<string, TResult> read,
        CancellationToken cancellationToken) =>
        ExecuteAsync<TResult, TResult>(request, scope, read, cancellationToken, false);

    private async Task<TResult> ExecuteAsync<TWire, TResult>(
        object request, DictionaryAiWorkScope scope, Func<string, TResult> read,
        CancellationToken cancellationToken, bool reviewOnly, string? wireSchemaVersion = null, bool allowRetry = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var wireSchema = wireSchemaVersion ?? scope.SchemaVersion;
        var modelProfile = OpenAiDictionaryPolicy.ModelFor(scope.SchemaVersion, wireSchemaVersion is not null, models);
        if (wireSchemaVersion is not null && (wireSchema != DictionaryAiCoreQualityContract.WireFor(scope.SchemaVersion)
            || request is not DictionaryAiCoreQualityRequest quality || quality.ParentSchemaVersion != scope.SchemaVersion
            || quality.Stage != scope.Stage))
            throw OpenAiDictionaryPolicy.Reject("invalid_request");
        if (!enabled)
        {
            throw OpenAiDictionaryPolicy.Reject("provider_disabled");
        }

        if (authorizers.Length != 1)
        {
            throw OpenAiDictionaryPolicy.Reject("work_authorization_required");
        }

        var journal = authorizers[0] is IDictionaryQueryWorkJournal candidateJournal && candidateJournal.OwnsQueryWork(scope)
            ? candidateJournal : null;
        if ((authorizers[0] is IDictionaryQueryWorkJournal { RequiresQueryWork: true }
            || scope.SchemaVersion == DictionaryQueryDiscoveryContract.SchemaVersion) && journal is null)
            throw OpenAiDictionaryPolicy.Reject("work_not_owned");
        ValidateScope(scope);
        runBudget?.EnsureCanStart();
        await operation.WaitAsync(cancellationToken);
        try
        {
            if (journal is not null)
            {
                identity = null;
                deadline = null;
                protocol = null;
                budget = new(enforceCostLimits);
            }
            var current = (scope.QueryText, scope.QueryLanguage, scope.LearningLanguage,
                scope.ReferenceLanguage, scope.CompletenessProfileVersion);
            if (identity is not null && identity.Value != current)
            {
                throw OpenAiDictionaryPolicy.Reject("session_scope_mismatch");
            }

            var requestedProtocol = DictionaryAiIdentityContract.IsIdentity(scope.SchemaVersion)
                || scope.SchemaVersion == DictionaryQueryDiscoveryContract.SchemaVersion ? "v2" : "v1";
            if (protocol is not null && protocol != requestedProtocol)
            {
                throw OpenAiDictionaryPolicy.Reject("session_scope_mismatch");
            }
            protocol = requestedProtocol;
            identity = current;
            var assessment = OpenAiDictionaryPolicy.IsCoverage(scope.SchemaVersion);
            deadline ??= UtcNow.AddSeconds(OpenAiDictionaryPolicy.IsCurrentVerb(scope.SchemaVersion)
                ? LexiLoop.Domain.Models.Dictionary.DictionaryQueryJob.FocusedVerbExecutionSeconds
                : assessment ? 180 : OpenAiDictionaryPolicy.IsCore(scope.Stage) ? 60 : 180);
            var permit = await PermitAsync(scope, null, cancellationToken);
            deadline = EffectiveDeadline(permit);
            var schema = OpenAiDictionarySchema.ForRequest<TWire>(scope.Stage, wireSchema, request);
            var context = JsonSerializer.SerializeToElement(request, request.GetType(), JsonOptions);
            ValidateContextStrings(context);
            var countRequest = new JsonObject
            {
                ["model"] = modelProfile.Model,
                ["instructions"] = OpenAiDictionaryPrompts.ForRequest(scope.Stage, wireSchema, request, models),
                ["input"] = request is DictionaryAiCoreQualityRequest { SchemaVersion: DictionaryAiCoreQualityContract.TranslationDefinitionSchema } packedQuality
                    ? OpenAiDictionaryQualityInput.Create(packedQuality) : context.GetRawText(),
                ["tools"] = new JsonArray(),
                ["text"] = new JsonObject
                {
                    ["format"] = new JsonObject
                    {
                        ["type"] = "json_schema", ["name"] = scope.Stage,
                        ["schema"] = schema, ["strict"] = true
                    }
                }
            };
            if (modelProfile.ReasoningEffort is not null)
                countRequest["reasoning"] = new JsonObject { ["effort"] = modelProfile.ReasoningEffort };
            if (models.PromptCaching) OpenAiDictionaryCacheTransport.AddBreakpoint(countRequest);
            var generation = (JsonObject)countRequest.DeepClone();
            var limits = OpenAiDictionaryPolicy.StageLimits(scope.Stage, scope.SchemaVersion, wireSchemaVersion is not null, models);
            generation["max_output_tokens"] = limits.MaxOutputTokens;
            generation["store"] = false;
            generation["service_tier"] = "default";
            if (modelProfile.SendPromptCacheOptions && (runBudget is not null || journal is not null))
                generation["prompt_cache_options"] = models.PromptCaching
                    ? new JsonObject { ["mode"] = "explicit", ["ttl"] = "30m" }
                    : new JsonObject { ["mode"] = "explicit" };
            var countBytes = Bytes(countRequest);
            var generationBytes = Bytes(generation);
            Guid? countAttemptId = journal is null ? null : await journal.PrepareCountAsync(scope, permit, cancellationToken);
            var counted = await SendAsync(scope, permit, "responses/input_tokens", countBytes,
                TimeSpan.FromSeconds(5), cancellationToken, countAttemptId);
            EnsureSuccess(counted);
            int input;
            using (var countDocument = OpenAiDictionaryTransport.Parse(counted.Body))
            {
                var root = countDocument.RootElement;
                if (!root.TryGetProperty("object", out var kind) || kind.GetString() != "response.input_tokens"
                    || !root.TryGetProperty("input_tokens", out var tokens) || !tokens.TryGetInt32(out input)
                    || input is <= 0 or > OpenAiDictionaryPolicy.MaxInputTokens)
                {
                    throw OpenAiDictionaryPolicy.Reject("input_token_limit");
                }
            }

            if (countAttemptId.HasValue)
            {
                using var settlement = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await journal!.SettleCountAsync(countAttemptId.Value, input, settlement.Token);
            }

            if (DictionaryLazyContract.IsLazy(scope.SchemaVersion) && input > 4096)
                throw OpenAiDictionaryPolicy.Reject("context_limit");
            for (var attempt = 0; attempt < 2; attempt++)
            {
                OpenAiDictionaryBudget.Reservation reservation;
                try
                {
                    reservation = budget.ReserveProfile(scope.LexemeRef, input, limits.MaxOutputTokens, modelProfile);
                }
                catch (DictionaryAiProviderException exception)
                    when (exception.ReasonCode is "chain_budget_limit" or "job_cost_limit")
                {
                    limiter.Disable();
                    throw;
                }

                var reservedUsd = reservation.Usd;
                OpenAiDictionaryRunBudget.Reservation? runReservation = null;
                var dispatchStarted = false;
                OpenAiDictionaryTransport.Reply reply;
                Guid? durableAttemptId = null;
                var durableSettled = false;
                var billingSettled = false;
                var failurePhase = "prepare";
                try
                {
                    runReservation = runBudget?.ReserveProfile(input, limits.MaxOutputTokens, modelProfile);
                    if (journal is not null)
                        durableAttemptId = await journal.PrepareGenerationAsync(scope, permit, countAttemptId!.Value,
                            input, limits.MaxOutputTokens, cancellationToken);
                    if (authorizers[0] is IDictionaryAiWorkAttemptRecorder recorder)
                    {
                        await recorder.RecordAttemptAsync(scope, permit, cancellationToken);
                    }

                    failurePhase = "dispatch";
                    reply = await SendAsync(scope, permit, "responses", generationBytes, limits.Timeout,
                        cancellationToken, durableAttemptId, () =>
                        {
                            if (runReservation is not null) runBudget!.MarkDispatched(runReservation);
                            dispatchStarted = true;
                        });
                    if (reply.Status != HttpStatusCode.OK)
                    {
                        if (journal is not null)
                            throw OpenAiDictionaryPolicy.Reject("unknown_billing");
                        var retryable = IsTransient(reply);
                        RegisterFailure(reply, retryable);
                        if (allowRetry && retryable && attempt == 0)
                        {
                            var delay = reply.RetryAfter ?? TimeSpan.FromMilliseconds(Random.Shared.Next(250, 1001));
                            if (delay < TimeSpan.Zero || delay > TimeSpan.FromSeconds(2)
                                || UtcNow.Add(delay) >= EffectiveDeadline(permit))
                            {
                                throw OpenAiDictionaryPolicy.Reject("provider_unavailable");
                            }

                            await Task.Delay(delay, cancellationToken);
                            continue;
                        }

                        throw OpenAiDictionaryPolicy.Reject("provider_unavailable");
                    }

                    failurePhase = "validate_billing";
                    using var document = OpenAiDictionaryTransport.Parse(reply.Body);
                    ValidateModel(document.RootElement, modelProfile.ResponseModel ?? modelProfile.Model);
                    if (runBudget is not null && document.RootElement.TryGetProperty("service_tier", out var tier)
                        && tier.GetString() != "default")
                        throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
                    var cache = runBudget is not null || journal is not null || models.ResearchExecution
                        ? ValidateRunUsage(document.RootElement, modelProfile) : DictionaryAiCacheUsage.None;
                    failurePhase = "settle_stage";
                    Settle(reservation, document.RootElement, cache);
                    if (durableAttemptId.HasValue)
                    {
                        failurePhase = "settle_durable";
                        using var settlement = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        var amount = Math.Ceiling(reservation.Usd * 100000000m) / 100000000m;
                        await journal!.SettleGenerationWithCacheAsync(durableAttemptId.Value, reservation.Input,
                            reservation.Output, reservation.Reasoning, amount, cache, settlement.Token);
                        durableSettled = true;
                    }
                    failurePhase = "settle_run";
                    if (runReservation is not null)
                        runBudget!.Settle(runReservation, reservation.Input, reservation.Output, reservation.Reasoning, cache);
                    billingSettled = true;
                    failurePhase = "read_payload";
                    var payload = Payload(document.RootElement, modelProfile.ResponseModel ?? modelProfile.Model);
                    if (payload.Length > (scope.Stage == "query_resolution" ? 32768 : 262144))
                    {
                        throw OpenAiDictionaryPolicy.Reject("response_limit");
                    }

                    failurePhase = "validate_candidate";
                    var result = read(payload);
                    if (!reviewOnly)
                    {
                        using var candidate = OpenAiDictionaryTransport.Parse(
                            System.Text.Encoding.UTF8.GetBytes(payload));
                        if (candidate.RootElement.GetProperty("correctionProposals").GetArrayLength() != 0)
                            throw OpenAiDictionaryPolicy.Reject("correction_required");
                    }

                    failurePhase = "reauthorize";
                    await PermitAsync(scope, permit, cancellationToken);
                    return result;
                }
                catch (Exception exception)
                {
                    ReportGenerationFailure(scope.Stage, failurePhase, billingSettled, permit.WorkItemId, runBudget?.RunId, exception,
                        wireSchema);
                    throw;
                }
                finally
                {
                    try
                    {
                        if (durableAttemptId.HasValue && !durableSettled)
                        {
                            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                            await journal!.UnknownAsync(durableAttemptId.Value, cleanup.Token);
                        }
                    }
                    finally
                    {
                        if (!dispatchStarted)
                        {
                            budget.CancelBeforeDispatch(reservation);
                            if (runReservation is not null) runBudget!.CancelBeforeDispatch(runReservation);
                        }
                        else if (runReservation is not null) runBudget!.Abandon(runReservation);
                        if (dispatchStarted) lock (usage)
                        {
                            usage.Add(new(permit.WorkItemId, scope.Stage, modelProfile.Model,
                                OpenAiDictionaryPolicy.Prompt(wireSchema, models), wireSchema,
                                scope.CompletenessProfileVersion, OpenAiDictionaryPolicy.Limits(wireSchema),
                                scope.LexemeRef, attempt + 1,
                                reservation.IsSettled ? reservation.Input : null,
                                reservation.IsSettled ? reservation.Output : null,
                                reservation.IsSettled ? reservation.Reasoning : null,
                                reservedUsd, reservation.IsSettled ? reservation.Usd : null,
                                reservation.IsSettled)
                            { CacheUsage = models.ResearchExecution && reservation.IsSettled ? reservation.Cache : null });
                        }
                    }
                }
            }

            throw OpenAiDictionaryPolicy.Reject("provider_unavailable");
        }
        catch (DictionaryAiContractException)
        {
            throw;
        }
        catch (DictionaryAiProviderException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (JsonException)
        {
            throw OpenAiDictionaryPolicy.Reject("invalid_provider_json");
        }
        catch (Exception)
        {
            throw OpenAiDictionaryPolicy.Reject("provider_failure");
        }
        finally
        {
            operation.Release();
        }
    }

    private async Task<OpenAiDictionaryTransport.Reply> SendAsync(
        DictionaryAiWorkScope scope, DictionaryAiWorkPermit expected, string endpoint, byte[] body,
        TimeSpan timeout, CancellationToken cancellationToken, Guid? durableAttemptId = null, Action? generationDispatch = null)
    {
        var permit = await PermitAsync(scope, expected, cancellationToken);
        var remaining = EffectiveDeadline(permit) - UtcNow;
        var leaseRemaining = permit.LeaseExpiresAtUtc - UtcNow;
        var limit = new[] { timeout, remaining, leaseRemaining }.Min();
        if (limit <= TimeSpan.Zero)
        {
            throw OpenAiDictionaryPolicy.Reject("deadline_exceeded");
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(limit);
        limiter.EnsureNotSuspended();
        using var request = transport.Prepare(endpoint, body);
        bounded.Token.ThrowIfCancellationRequested();
        runBudget?.EnsureCanDispatch();
        // Durable dispatch authorization is conservative: an ambiguous gate outcome retains the reservation.
        if (durableAttemptId.HasValue) generationDispatch?.Invoke();
        using var slot = durableAttemptId.HasValue && authorizers[0] is IDictionaryQueryWorkJournal journal
            ? await journal.DispatchAsync(durableAttemptId.Value, bounded.Token) : limiter.Enter();
        try
        {
            runBudget?.EnsureCanDispatch();
            if (!durableAttemptId.HasValue) generationDispatch?.Invoke();
            var reply = await transport.SendAsync(request, bounded.Token);
            if (reply.Status == HttpStatusCode.OK)
            {
                limiter.Success();
            }

            return reply;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            limiter.TransientFailure();
            throw OpenAiDictionaryPolicy.Reject("provider_timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            limiter.TransientFailure();
            throw OpenAiDictionaryPolicy.Reject("provider_unavailable");
        }
    }

    private async ValueTask<DictionaryAiWorkPermit> PermitAsync(
        DictionaryAiWorkScope scope, DictionaryAiWorkPermit? expected, CancellationToken cancellationToken)
    {
        var remaining = (deadline ?? UtcNow.AddSeconds(60)) - UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            throw OpenAiDictionaryPolicy.Reject("deadline_exceeded");
        }

        var limit = remaining < TimeSpan.FromSeconds(5) ? remaining : TimeSpan.FromSeconds(5);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(limit);
        DictionaryAiWorkPermit? permit;
        try
        {
            permit = await authorizers[0].GetPermitAsync(scope, bounded.Token).AsTask()
                .WaitAsync(limit, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
        {
            throw OpenAiDictionaryPolicy.Reject("work_authorization_timeout");
        }

        var now = UtcNow;
        if (permit is null || permit.WorkItemId == Guid.Empty || permit.LeaseToken == Guid.Empty
            || permit.LeaseExpiresAtUtc.Kind != DateTimeKind.Utc || permit.DeadlineUtc.Kind != DateTimeKind.Utc
            || permit.LeaseExpiresAtUtc <= now || permit.LeaseExpiresAtUtc > now.AddSeconds(120)
            || permit.DeadlineUtc <= now
            || (expected is not null
                && (permit.WorkItemId != expected.WorkItemId || permit.LeaseToken != expected.LeaseToken)))
        {
            throw OpenAiDictionaryPolicy.Reject("work_not_owned");
        }

        if (now >= EffectiveDeadline(permit))
        {
            throw OpenAiDictionaryPolicy.Reject("deadline_exceeded");
        }

        return permit;
    }

    private void EnsureSuccess(OpenAiDictionaryTransport.Reply reply)
    {
        if (reply.Status == HttpStatusCode.OK)
        {
            return;
        }

        RegisterFailure(reply, IsTransient(reply));
        throw OpenAiDictionaryPolicy.Reject("token_count_unavailable");
    }

    private void RegisterFailure(OpenAiDictionaryTransport.Reply reply, bool transient)
    {
        if (transient)
        {
            limiter.TransientFailure();
        }
        else if (reply.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            or HttpStatusCode.TooManyRequests)
        {
            limiter.Disable();
        }
    }

    private static bool IsTransient(OpenAiDictionaryTransport.Reply reply)
    {
        if ((int)reply.Status is 500 or 502 or 503 or 504)
        {
            return true;
        }

        if (reply.Status != HttpStatusCode.TooManyRequests)
        {
            return false;
        }

        try
        {
            using var document = OpenAiDictionaryTransport.Parse(reply.Body);
            return document.RootElement.GetProperty("error").GetProperty("code").GetString()
                == "rate_limit_exceeded";
        }
        catch
        {
            return false;
        }
    }

    private void Settle(OpenAiDictionaryBudget.Reservation reservation, JsonElement root, DictionaryAiCacheUsage cache)
    {
        try
        {
            var values = root.GetProperty("usage");
            var input = values.GetProperty("input_tokens").GetInt32();
            var output = values.GetProperty("output_tokens").GetInt32();
            var reasoning = values.TryGetProperty("output_tokens_details", out var details)
                && details.ValueKind == JsonValueKind.Object
                && details.TryGetProperty("reasoning_tokens", out var count) ? count.GetInt32() : 0;
            budget.Settle(reservation, input, output, reasoning, cache);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException
            or FormatException or OverflowException or DictionaryAiProviderException)
        {
            limiter.Disable();
            throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
        }
    }

    private DictionaryAiCacheUsage ValidateRunUsage(JsonElement root, OpenAiDictionaryModelProfile profile)
    {
        var cache = OpenAiDictionaryCacheTransport.ReadUsage(root, models.PromptCaching);
        var usage = root.GetProperty("usage");
        _ = profile.Cost(usage.GetProperty("input_tokens").GetInt32(), usage.GetProperty("output_tokens").GetInt32(), cache);
        return cache;
    }

    private void ValidateModel(JsonElement root, string expectedModel)
    {
        if (!root.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.String
            || model.GetString() != expectedModel)
        {
            limiter.Disable();
            throw OpenAiDictionaryPolicy.Reject("model_mismatch");
        }
    }

    private void ReportGenerationFailure(string stage, string phase, bool billingSettled,
        Guid workItemId, Guid? runId, Exception exception, string schemaVersion)
    {
        try
        {
            // Never attach the exception itself: messages may contain HTTP bodies or connection details.
            logger?.LogWarning("Dictionary AI failure: Stage={Stage}, Schema={SchemaVersion}, Phase={Phase}, "
                + "WorkItemId={WorkItemId}, BillingSettled={BillingSettled}, FailureKind={FailureKind}, ReasonCode={ReasonCode}, ExceptionType={ExceptionType}, "
                + "ValidationRule={ValidationRule}, ProviderStatus={ProviderStatus}, IncompleteReason={IncompleteReason}, OutputItemCount={OutputItemCount}, OutputKinds={OutputKinds}, OutputPhases={OutputPhases}",
                stage, schemaVersion, phase, workItemId, billingSettled,
                exception is DictionaryAiContractException ? "invalid_candidate"
                    : exception is DictionaryAiProviderException { ReasonCode: "insufficient_confidence" } ? "linguistic_uncertainty"
                    : exception is DictionaryAiProviderException ? "provider_rejection" : "unexpected_failure",
                exception switch
                {
                    DictionaryAiProviderException provider => provider.ReasonCode,
                    DictionaryAiContractException contract => contract.ReasonCode,
                    _ => "unexpected_failure"
                },
                exception.GetType().Name, (exception as DictionaryAiContractException)?.ValidationRule
                    ?? (exception is DictionaryAiContractException ? schemaVersion switch
                    {
                        DictionaryLazyContract.ResolutionSchema => "resolution_envelope_or_json",
                        DictionaryLazyContract.GrammarSchema => "grammar_envelope_or_json",
                        DictionaryLazyContract.DetailsSchema => "details_envelope_or_json",
                        DictionaryLazyContract.CoreSchema or DictionaryLazyContract.CoreV2Schema or DictionaryLazyContract.CoreV3Schema => "core_envelope_or_json",
                        DictionaryLazyContract.DetailsV2Schema or DictionaryLazyContract.DetailsV3Schema => "details_envelope_or_json",
                        _ => null
                    } : null),
                exception.Data["ProviderStatus"], exception.Data["IncompleteReason"], exception.Data["OutputItemCount"], exception.Data["OutputKinds"], exception.Data["OutputPhases"]);
        }
        catch { }
        try
        {
            if (!Diagnostics.IsEnabled("GenerationRejected")) return;
            var database = exception.GetBaseException() as Npgsql.PostgresException;
            Diagnostics.Write("GenerationRejected", new
            {
                Stage = stage, Phase = phase, BillingSettled = billingSettled,
                WorkItemId = workItemId, RunId = runId,
                ReasonCode = (exception as DictionaryAiProviderException)?.ReasonCode,
                ExceptionType = exception.GetType().Name,
                ValidationRule = (exception as DictionaryAiContractException)?.ValidationRule,
                ProviderStatus = exception.Data["ProviderStatus"], IncompleteReason = exception.Data["IncompleteReason"],
                OutputItemCount = exception.Data["OutputItemCount"], OutputKinds = exception.Data["OutputKinds"], OutputPhases = exception.Data["OutputPhases"],
                DatabaseErrorCode = database?.SqlState, ConstraintName = database?.ConstraintName
            });
        }
        catch { }
    }

    private static byte[] Bytes(JsonObject request)
    {
        var result = JsonSerializer.SerializeToUtf8Bytes(request, JsonOptions);
        return result.Length <= OpenAiDictionaryPolicy.MaxRequestBytes
            ? result : throw OpenAiDictionaryPolicy.Reject("request_limit");
    }

    private static void ValidateScope(DictionaryAiWorkScope scope)
    {
        if (scope.QueryText.Length > 256 || scope.LearningLanguage != "de" || scope.ReferenceLanguage != "en"
            || scope.CompletenessProfileVersion != OpenAiDictionaryPolicy.ProfileVersion)
        {
            throw OpenAiDictionaryPolicy.Reject("unsupported_profile");
        }
    }

    private static void ValidateContextStrings(JsonElement context)
    {
        if (context.ValueKind == JsonValueKind.String && context.GetString()!.Length > 4096)
        {
            throw OpenAiDictionaryPolicy.Reject("context_limit");
        }

        if (context.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in context.EnumerateObject())
            {
                ValidateContextStrings(property.Value);
            }
        }
        else if (context.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in context.EnumerateArray())
            {
                ValidateContextStrings(item);
            }
        }
    }

    private static void RequireVerb(string pos, string lemma)
    {
        if (pos != "verb" || lemma.Length > 256)
        {
            throw OpenAiDictionaryPolicy.Reject("unsupported_profile");
        }
    }

    private static DictionaryAiWorkScope ComponentScope(
        string stage, string schema, string profile, string text, string queryLanguage,
        string learning, string reference, DictionaryAiComponentContext context) =>
        new(stage, schema, profile, text, queryLanguage, learning, reference, context.LexemeRef);

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private DateTime EffectiveDeadline(DictionaryAiWorkPermit permit) =>
        deadline is not null && deadline < permit.DeadlineUtc ? deadline.Value : permit.DeadlineUtc;
}
