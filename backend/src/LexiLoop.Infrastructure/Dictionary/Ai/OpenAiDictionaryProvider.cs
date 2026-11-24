using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryProvider :
    IDictionaryAiQueryResolutionProvider, IDictionaryAiSenseInventoryProvider,
    IDictionaryAiTranslationCompletionProvider, IDictionaryAiGrammarProvider,
    IDictionaryAiLexicalRelationsProvider, IDictionaryAiPronunciationProvider,
    IDictionaryAiProviderSession, IDictionaryCoreCoverageProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly OpenAiDictionaryTransport transport;
    private readonly OpenAiDictionaryCallLimiter limiter;
    private readonly IDictionaryAiWorkAuthorizer[] authorizers;
    private readonly bool enabled;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly OpenAiDictionaryBudget budget = new();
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

    public OpenAiDictionaryProvider(
        OpenAiDictionaryTransport transport,
        OpenAiDictionaryCallLimiter limiter,
        IEnumerable<IDictionaryAiWorkAuthorizer> authorizers,
        bool enabled = false,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(limiter);
        ArgumentNullException.ThrowIfNull(authorizers);
        this.transport = transport;
        this.limiter = limiter;
        this.authorizers = authorizers.ToArray();
        this.enabled = enabled;
        clock = timeProvider ?? TimeProvider.System;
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

    private async Task<TResult> ExecuteAsync<TResult>(
        object request, DictionaryAiWorkScope scope, Func<string, TResult> read,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!enabled)
        {
            throw OpenAiDictionaryPolicy.Reject("provider_disabled");
        }

        if (authorizers.Length != 1)
        {
            throw OpenAiDictionaryPolicy.Reject("work_authorization_required");
        }

        ValidateScope(scope);
        await operation.WaitAsync(cancellationToken);
        try
        {
            var current = (scope.QueryText, scope.QueryLanguage, scope.LearningLanguage,
                scope.ReferenceLanguage, scope.CompletenessProfileVersion);
            if (identity is not null && identity.Value != current)
            {
                throw OpenAiDictionaryPolicy.Reject("session_scope_mismatch");
            }

            identity = current;
            var assessment = scope.SchemaVersion == DictionaryCoreCoverageContract.SchemaVersion;
            deadline ??= UtcNow.AddSeconds(assessment ? 180 : OpenAiDictionaryPolicy.IsCore(scope.Stage) ? 60 : 180);
            var permit = await PermitAsync(scope, null, cancellationToken);
            deadline = EffectiveDeadline(permit);
            var schema = OpenAiDictionarySchema.Create<TResult>(scope.Stage, scope.SchemaVersion);
            var context = JsonSerializer.SerializeToElement(request, request.GetType(), JsonOptions);
            ValidateContextStrings(context);
            var countRequest = new JsonObject
            {
                ["model"] = OpenAiDictionaryPolicy.Model,
                ["instructions"] = OpenAiDictionaryPrompts.For(scope.Stage, scope.SchemaVersion),
                ["input"] = context.GetRawText(),
                ["reasoning"] = new JsonObject { ["effort"] = "none" },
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
            var generation = (JsonObject)countRequest.DeepClone();
            var limits = OpenAiDictionaryPolicy.StageLimits(scope.Stage, scope.SchemaVersion);
            generation["max_output_tokens"] = limits.MaxOutputTokens;
            generation["store"] = false;
            generation["service_tier"] = "default";
            var countBytes = Bytes(countRequest);
            var generationBytes = Bytes(generation);
            var counted = await SendAsync(scope, permit, "responses/input_tokens", countBytes,
                TimeSpan.FromSeconds(5), cancellationToken);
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

            for (var attempt = 0; attempt < 2; attempt++)
            {
                OpenAiDictionaryBudget.Reservation reservation;
                try
                {
                    reservation = budget.Reserve(scope.LexemeRef, input, limits.MaxOutputTokens);
                }
                catch (DictionaryAiProviderException exception)
                    when (exception.ReasonCode is "chain_budget_limit" or "job_cost_limit")
                {
                    limiter.Disable();
                    throw;
                }

                var reservedUsd = reservation.Usd;
                OpenAiDictionaryTransport.Reply reply;
                try
                {
                    if (authorizers[0] is IDictionaryAiWorkAttemptRecorder recorder)
                    {
                        await recorder.RecordAttemptAsync(scope, permit, cancellationToken);
                    }

                    reply = await SendAsync(scope, permit, "responses", generationBytes, limits.Timeout,
                        cancellationToken);
                    if (reply.Status != HttpStatusCode.OK)
                    {
                        var retryable = IsTransient(reply);
                        RegisterFailure(reply, retryable);
                        if (retryable && attempt == 0)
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

                    using var document = OpenAiDictionaryTransport.Parse(reply.Body);
                    Settle(reservation, document.RootElement);
                    var payload = Payload(document.RootElement);
                    if (payload.Length > (scope.Stage == "query_resolution" ? 32768 : 262144))
                    {
                        throw OpenAiDictionaryPolicy.Reject("response_limit");
                    }

                    var result = read(payload);
                    using var candidate = OpenAiDictionaryTransport.Parse(
                        System.Text.Encoding.UTF8.GetBytes(payload));
                    if (candidate.RootElement.GetProperty("correctionProposals").GetArrayLength() != 0)
                    {
                        throw OpenAiDictionaryPolicy.Reject("correction_required");
                    }

                    await PermitAsync(scope, permit, cancellationToken);
                    return result;
                }
                finally
                {
                    lock (usage)
                    {
                        usage.Add(new(permit.WorkItemId, scope.Stage, OpenAiDictionaryPolicy.Model,
                            assessment ? DictionaryCoreCoverageContract.PromptVersion : OpenAiDictionaryPolicy.PromptVersion, scope.SchemaVersion,
                            scope.CompletenessProfileVersion, assessment ? DictionaryCoreCoverageContract.LimitsVersion : OpenAiDictionaryPolicy.LimitsVersion,
                            scope.LexemeRef, attempt + 1,
                            reservation.IsSettled ? reservation.Input : null,
                            reservation.IsSettled ? reservation.Output : null,
                            reservation.IsSettled ? reservation.Reasoning : null,
                            reservedUsd, reservation.IsSettled ? reservation.Usd : null,
                            reservation.IsSettled));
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
        TimeSpan timeout, CancellationToken cancellationToken)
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
        using var slot = limiter.Enter();
        try
        {
            var reply = await transport.SendAsync(endpoint, body, bounded.Token);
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

    private void Settle(OpenAiDictionaryBudget.Reservation reservation, JsonElement root)
    {
        try
        {
            var values = root.GetProperty("usage");
            var input = values.GetProperty("input_tokens").GetInt32();
            var output = values.GetProperty("output_tokens").GetInt32();
            var reasoning = values.TryGetProperty("output_tokens_details", out var details)
                && details.ValueKind == JsonValueKind.Object
                && details.TryGetProperty("reasoning_tokens", out var count) ? count.GetInt32() : 0;
            budget.Settle(reservation, input, output, reasoning);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException
            or FormatException or OverflowException or DictionaryAiProviderException)
        {
            limiter.Disable();
            throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
        }
    }

    private string Payload(JsonElement root)
    {
        if (!root.TryGetProperty("model", out var model) || model.GetString() != OpenAiDictionaryPolicy.Model)
        {
            limiter.Disable();
            throw OpenAiDictionaryPolicy.Reject("model_mismatch");
        }

        if (!root.TryGetProperty("status", out var status) || status.GetString() != "completed"
            || (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
            || (root.TryGetProperty("incomplete_details", out var incomplete)
                && incomplete.ValueKind != JsonValueKind.Null)
            || !root.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array
            || output.GetArrayLength() != 1)
        {
            throw OpenAiDictionaryPolicy.Reject("incomplete_provider_response");
        }

        var message = output[0];
        if (message.GetProperty("type").GetString() != "message"
            || message.GetProperty("role").GetString() != "assistant"
            || message.GetProperty("status").GetString() != "completed")
        {
            throw OpenAiDictionaryPolicy.Reject("unexpected_provider_output");
        }

        var content = message.GetProperty("content");
        if (content.ValueKind != JsonValueKind.Array || content.GetArrayLength() != 1
            || content[0].GetProperty("type").GetString() != "output_text")
        {
            throw OpenAiDictionaryPolicy.Reject("provider_refusal");
        }

        return content[0].GetProperty("text").GetString()
            ?? throw OpenAiDictionaryPolicy.Reject("invalid_provider_response");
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
