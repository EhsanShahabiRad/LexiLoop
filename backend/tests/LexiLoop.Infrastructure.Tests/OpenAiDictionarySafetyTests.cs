using System.Net;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryProviderTests;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionarySafetyTests
{
    [Theory]
    [InlineData("""{"object":"response.input_tokens","input_tokens":0}""", "input_token_limit")]
    [InlineData("""{"object":"response.input_tokens","input_tokens":16385}""", "input_token_limit")]
    [InlineData("""{"object":"other","input_tokens":10}""", "input_token_limit")]
    [InlineData("""{"object":"response.input_tokens"}""", "input_token_limit")]
    [InlineData("""{"object":"response.input_tokens","input_tokens":1,"input_tokens":2}""", "invalid_provider_json")]
    [InlineData("{", "invalid_provider_json")]
    public async Task Unusable_input_counts_never_reach_generation(string body, string reason)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (_, _) => Task.FromResult(Reply(body));
        await Reject(reason, () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.True(Assert.Single(rig.Calls).IsCount);
        Assert.Empty(rig.Provider.Usage);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    [InlineData(429)]
    public async Task Only_confirmed_transient_generation_failures_get_one_retry(int status)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var attempts = 0;
        rig.Respond = (call, _) => Task.FromResult(!call.IsCount && ++attempts == 1
            ? Reply("""{"error":{"code":"rate_limit_exceeded"}}""", status, 0)
            : rig.DefaultReply(call));
        await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        Assert.Equal(3, rig.Calls.Count);
        Assert.Equal(2, rig.Provider.Usage.Count);
        Assert.False(rig.Provider.Usage[0].IsSettled);
        Assert.Null(rig.Provider.Usage[0].InputTokens);
        Assert.True(rig.Provider.Usage[1].IsSettled);
        Assert.Equal(rig.Calls[1].Body, rig.Calls[2].Body);
    }

    [Fact]
    public async Task A_second_transient_failure_is_not_retried_again()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) : Reply("{}", 503, 0));
        await Reject("provider_unavailable", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(3, rig.Calls.Count);
        Assert.Equal(2, rig.Provider.Usage.Count);
        Assert.All(rig.Provider.Usage, item => Assert.False(item.IsSettled));
    }

    [Theory]
    [InlineData(400, "bad_request", false)]
    [InlineData(401, "invalid_api_key", true)]
    [InlineData(403, "forbidden", true)]
    [InlineData(404, "model_not_found", false)]
    [InlineData(422, "invalid_schema", false)]
    [InlineData(429, "insufficient_quota", true)]
    [InlineData(429, "billing_hard_limit_reached", true)]
    public async Task Permanent_errors_are_not_retried_and_auth_or_quota_suspend_the_provider(
        int status, string code, bool suspended)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(new JsonObject { ["error"] = new JsonObject { ["code"] = code } }.ToJsonString(), status));
        await Reject("provider_unavailable", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
        if (suspended)
        {
            await Reject("provider_suspended", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
            Assert.Equal(2, rig.Calls.Count);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Count_errors_never_retry_and_long_retry_after_never_sleeps(bool countFails)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount == countFails
            ? Reply("{}", 503, 3) : rig.DefaultReply(call));
        await Reject(countFails ? "token_count_unavailable" : "provider_unavailable",
            () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(countFails ? 1 : 2, rig.Calls.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ambiguous_network_or_timeout_failure_retains_reservation_without_retry(bool timeout)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => call.IsCount ? Task.FromResult(rig.DefaultReply(call))
            : Task.FromException<HttpResponseMessage>(timeout
                ? new TaskCanceledException("synthetic private response")
                : new HttpRequestException("synthetic private response"));
        await Reject(timeout ? "provider_timeout" : "provider_unavailable",
            () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
        var usage = Assert.Single(rig.Provider.Usage);
        Assert.False(usage.IsSettled);
        Assert.Null(usage.InputTokens);
        Assert.Equal(100 * OpenAiDictionaryPolicy.InputUsdPerToken
            + 2048 * OpenAiDictionaryPolicy.OutputUsdPerToken, usage.ReservedUsd);
    }

    [Fact]
    public async Task Cancellation_does_not_leak_handler_messages_or_retry()
    {
        using var rig = new OpenAiDictionaryTestRig();
        using var cancellation = new CancellationTokenSource();
        rig.Respond = (call, _) =>
        {
            if (call.IsCount)
            {
                return Task.FromResult(rig.DefaultReply(call));
            }

            cancellation.Cancel();
            throw new OperationCanceledException("synthetic private response", cancellation.Token);
        };
        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!, cancellation.Token));
        Assert.DoesNotContain("synthetic", exception.Message);
        Assert.Null(exception.InnerException);
        Assert.Equal(2, rig.Calls.Count);
        Assert.False(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData("incomplete", "incomplete_provider_response")]
    [InlineData("refusal", "provider_refusal")]
    [InlineData("tool", "unexpected_provider_output")]
    [InlineData("multiple", "incomplete_provider_response")]
    [InlineData("model", "model_mismatch")]
    [InlineData("malformed", "invalid_provider_json")]
    [InlineData("duplicate", "invalid_provider_json")]
    [InlineData("oversize", "response_limit")]
    public async Task Invalid_envelopes_cannot_bypass_strict_stage_validation(string kind, string reason)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var envelope = Envelope(Json(rig.Fixture.QueryResult));
        switch (kind)
        {
            case "incomplete":
                envelope["status"] = "incomplete";
                break;
            case "refusal":
                envelope["output"]![0]!["content"]![0]!["type"] = "refusal";
                break;
            case "tool":
                envelope["output"]![0]!["type"] = "function_call";
                break;
            case "multiple":
                envelope["output"]!.AsArray().Add(envelope["output"]![0]!.DeepClone());
                break;
            case "model":
                envelope["model"] = "unapproved-model";
                break;
        }

        var body = kind switch
        {
            "malformed" => "{",
            "duplicate" => """{"model":"one","model":"two"}""",
            "oversize" => new string('x', OpenAiDictionaryPolicy.MaxResponseBytes + 1),
            _ => envelope.ToJsonString()
        };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) : Reply(body));
        await Reject(reason, () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("negative")]
    [InlineData("input")]
    [InlineData("output")]
    [InlineData("reasoning")]
    public async Task Unreconcilable_usage_disables_further_calls_and_keeps_reserved_cost(string kind)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var envelope = Envelope(Json(rig.Fixture.QueryResult));
        switch (kind)
        {
            case "missing":
                envelope.Remove("usage");
                break;
            case "negative":
                envelope["usage"]!["output_tokens"] = -1;
                break;
            case "input":
                envelope["usage"]!["input_tokens"] = 101;
                break;
            case "output":
                envelope["usage"]!["output_tokens"] = 2049;
                break;
            case "reasoning":
                envelope["usage"]!["output_tokens_details"]!["reasoning_tokens"] = 11;
                break;
        }

        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(envelope.ToJsonString()));
        await Reject("usage_mismatch", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        await Reject("provider_suspended", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
        Assert.False(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Fact]
    public async Task Rate_limit_counts_both_input_counts_and_generation_calls()
    {
        using var rig = new OpenAiDictionaryTestRig();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        }

        await Reject("rate_limit", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(20, rig.Calls.Count);
        rig.Clock.Advance(61);
        using var next = new OpenAiDictionaryTestRig(clock: rig.Clock, limiter: rig.Limiter);
        await next.Provider.ResolveAsync(next.Fixture.QueryRequest!);
        Assert.Equal(2, next.Calls.Count);
    }

    [Fact]
    public async Task Five_transient_failures_open_the_shared_circuit_and_a_later_probe_recovers()
    {
        var clock = new TestClock();
        var limiter = new OpenAiDictionaryCallLimiter(clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failing = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
            failing.Respond = (_, _) => Task.FromResult(Reply("{}", 503));
            await Reject("token_count_unavailable", () => failing.Provider.ResolveAsync(failing.Fixture.QueryRequest!));
        }

        using var next = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
        await Reject("circuit_open", () => next.Provider.ResolveAsync(next.Fixture.QueryRequest!));
        Assert.Empty(next.Calls);
        clock.Advance(61);
        using var probe = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
        await probe.Provider.ResolveAsync(probe.Fixture.QueryRequest!);
        Assert.Equal(2, probe.Calls.Count);
    }

    [Fact]
    public async Task Shared_limiter_allows_only_two_simultaneous_external_calls()
    {
        var clock = new TestClock();
        var limiter = new OpenAiDictionaryCallLimiter(clock);
        using var first = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
        using var second = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
        using var third = new OpenAiDictionaryTestRig(clock: clock, limiter: limiter);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        async Task<HttpResponseMessage> Block(OpenAiDictionaryTestRig rig, CapturedRequest call, CancellationToken token)
        {
            if (call.IsCount)
            {
                if (Interlocked.Increment(ref count) == 2)
                {
                    entered.TrySetResult();
                }

                await release.Task.WaitAsync(token);
            }

            return rig.DefaultReply(call);
        }

        first.Respond = (call, token) => Block(first, call, token);
        second.Respond = (call, token) => Block(second, call, token);
        var firstTask = first.Provider.ResolveAsync(first.Fixture.QueryRequest!);
        var secondTask = second.Provider.ResolveAsync(second.Fixture.QueryRequest!);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await Reject("rate_limit", () => third.Provider.ResolveAsync(third.Fixture.QueryRequest!));
            Assert.Empty(third.Calls);
        }
        finally
        {
            release.TrySetResult();
        }

        await Task.WhenAll(firstTask, secondTask);
    }

    [Fact]
    public async Task Aggregate_chain_input_budget_rejects_the_fourth_maximum_sized_input()
    {
        using var rig = new OpenAiDictionaryTestRig(enforceCostLimits: false);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount
            ? Reply("""{"object":"response.input_tokens","input_tokens":16384}""")
            : Reply(Envelope(Json(rig.Fixture.PronunciationResult), 16384).ToJsonString()));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await rig.Provider.EnrichAsync(rig.Fixture.PronunciationRequest);
        }

        await Reject("chain_budget_limit", () => rig.Provider.EnrichAsync(rig.Fixture.PronunciationRequest));
        Assert.Equal(7, rig.Calls.Count);
        Assert.True(rig.Calls[^1].IsCount);
        Assert.Equal(3, rig.Provider.Usage.Count);
        await Reject("provider_suspended", () => rig.Provider.EnrichAsync(rig.Fixture.PronunciationRequest));
        Assert.Equal(7, rig.Calls.Count);
    }

    [Fact]
    public async Task Aggregate_job_cost_cannot_be_reset_by_a_new_lexeme_reference()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount
            ? Reply("""{"object":"response.input_tokens","input_tokens":16384}""")
            : Reply(Envelope(Json(rig.Fixture.GrammarResult), 16384, 16384).ToJsonString()));
        for (var attempt = 0; attempt < 11; attempt++)
        {
            var request = rig.Fixture.GrammarRequest with
            {
                ExistingData = rig.Fixture.GrammarRequest.ExistingData with
                {
                    Lexeme = rig.Fixture.GrammarRequest.ExistingData.Lexeme with { LexemeRef = $"lexeme_{attempt + 1}" }
                }
            };
            if (attempt == 10)
            {
                await Reject("job_cost_limit", () => rig.Provider.EnrichAsync(request));
            }
            else
            {
                await rig.Provider.EnrichAsync(request);
            }

            rig.Clock.Advance(7);
        }

        Assert.Equal(21, rig.Calls.Count);
        Assert.Equal(0.098304m, rig.Provider.Usage.Sum(item => item.SettledUsd));
    }

    [Fact]
    public async Task Absolute_core_deadline_includes_counting_and_blocks_generation_after_expiry()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) =>
        {
            rig.Clock.Advance(60);
            return Task.FromResult(rig.DefaultReply(call));
        };
        await Reject("deadline_exceeded", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.True(Assert.Single(rig.Calls).IsCount);
    }

    [Theory]
    [InlineData("extra")]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("wrong_language")]
    [InlineData("too_many_candidates")]
    public async Task Invalid_candidate_content_is_not_retried(string kind)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var payload = JsonNode.Parse(Json(rig.Fixture.QueryResult))!;
        switch (kind)
        {
            case "extra":
                payload["wordId"] = Guid.NewGuid().ToString();
                break;
            case "missing":
                payload.AsObject().Remove("schemaVersion");
                break;
            case "wrong_language":
                payload["data"]!["candidates"]![0]!["matchType"] = "headword";
                break;
            case "too_many_candidates":
                for (var index = 0; index < 16; index++)
                {
                    payload["data"]!["candidates"]!.AsArray().Add(
                        payload["data"]!["candidates"]![0]!.DeepClone());
                }

                break;
        }

        var raw = kind == "duplicate"
            ? payload.ToJsonString().Replace("\"stage\":", "\"stage\":\"query_resolution\",\"stage\":")
            : payload.ToJsonString();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(Envelope(raw).ToJsonString()));
        await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
    }

    [Theory]
    [InlineData("noun")]
    [InlineData("long_lemma")]
    [InlineData("long_query")]
    public async Task Out_of_pilot_context_never_reaches_the_provider(string kind)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = rig.Fixture.SenseRequest;
        var request = original with
        {
            QueryText = kind == "long_query" ? new string('a', 257) : original.QueryText,
            ExistingData = original.ExistingData with
            {
                Lemma = kind == "long_lemma" ? new string('a', 257) : original.ExistingData.Lemma,
                PartOfSpeechCode = kind == "noun" ? "noun" : "verb"
            }
        };
        await Reject("unsupported_profile", () => rig.Provider.ReviewAsync(request));
        Assert.Empty(rig.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Target_lookup_has_its_own_lemma_and_form_bounds(bool tooManyForms)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = rig.Fixture.TranslationResult;
        var item = original.Data!.NewTranslations[0] with
        {
            TargetLookup = new(tooManyForms ? "leave" : new string('a', 257), "verb", "word",
                tooManyForms
                    ? Enumerable.Range(0, 33).Select(index => new DictionaryAiLookupForm($"form{index}", "other")).ToArray()
                    : [])
        };
        var result = original with { Data = original.Data with { NewTranslations = [item] } };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(Envelope(Json(result)).ToJsonString()));
        await Reject("target_form_limit", () => rig.Provider.CompleteAsync(rig.Fixture.TranslationRequest));
        Assert.Equal(2, rig.Calls.Count);
    }

    [Fact]
    public async Task Oversized_serialized_context_fails_before_counting()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var original = rig.Fixture.SenseRequest;
        var request = original with
        {
            ExistingData = original.ExistingData with
            {
                Senses = Enumerable.Range(0, 64).Select(index =>
                    new DictionaryAiSenseContext($"sense_{index}", new string('a', 4096), "de",
                        new string('b', 4096), null, null, [])).ToArray()
            }
        };
        await Reject("request_limit", () => rig.Provider.ReviewAsync(request));
        Assert.Empty(rig.Calls);
        Assert.Equal(0, rig.CredentialReads);
    }

    [Fact]
    public async Task Earlier_authorized_deadline_cannot_be_extended_by_a_later_permit()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Authorizer.Change = (_, number, permit) => number == 1
            ? permit with { DeadlineUtc = rig.Clock.GetUtcNow().UtcDateTime.AddSeconds(5) } : permit;
        rig.Respond = (call, _) =>
        {
            rig.Clock.Advance(6);
            return Task.FromResult(rig.DefaultReply(call));
        };
        await Reject("deadline_exceeded", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.True(Assert.Single(rig.Calls).IsCount);
    }
}
