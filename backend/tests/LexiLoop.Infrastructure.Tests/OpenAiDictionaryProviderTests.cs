using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryProviderTests
{
    [Fact]
    public async Task All_six_stages_use_matching_counted_strict_schemas_and_preserve_handoffs()
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = async (call, _) =>
        {
            using var reply = rig.DefaultReply(call);
            if (call.IsCount) return Reply(await reply.Content.ReadAsStringAsync());
            var envelope = JsonNode.Parse(await reply.Content.ReadAsStringAsync())!;
            envelope["text"] = JsonNode.Parse(call.Body)!["text"]!.DeepClone();
            return Reply(envelope.ToJsonString());
        };
        var batch = rig.Fixture;
        var before = Json(batch);
        var actual = batch with
        {
            QueryResult = await rig.Provider.ResolveAsync(batch.QueryRequest!),
            SenseResult = await rig.Provider.ReviewAsync(batch.SenseRequest),
            TranslationResult = await rig.Provider.CompleteAsync(batch.TranslationRequest),
            GrammarResult = await rig.Provider.EnrichAsync(batch.GrammarRequest),
            RelationsResult = await rig.Provider.EnrichAsync(batch.RelationsRequest),
            PronunciationResult = await rig.Provider.EnrichAsync(batch.PronunciationRequest)
        };
        var limits = new DictionaryAiComponentLimits(4096, 64, 256, 32, 128, 8, 8, 16, 262144);
        new DictionaryAiStageBatchContract(
            new(new(256, 256, 16, 32768), ["de", "en"], ["verb"]),
            new(new(4096, 64, 8, 256, 262144), ["de", "en"], ["verb"]),
            new(limits, ["de", "en"], ["verb"]),
            new(limits, ["de", "en"], ["verb"]),
            new(limits, 256, "abcdefghijklmnopqrstuvwxyzɡə", ["de", "en"], ["verb"])).Validate(actual);
        Assert.Equal(before, Json(batch));
        Assert.Equal(12, rig.Calls.Count);
        Assert.Equal(24, rig.Authorizer.Calls);
        Assert.Equal(12, rig.CredentialReads);
        for (var index = 0; index < rig.Calls.Count; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generation = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            Assert.Equal("https://api.openai.com/v1/responses/input_tokens", rig.Calls[index].Uri);
            Assert.Equal("https://api.openai.com/v1/responses", rig.Calls[index + 1].Uri);
            Assert.Equal("Bearer", rig.Calls[index].AuthorizationScheme);
            foreach (var key in new[] { "model", "input", "instructions", "reasoning", "tools", "text" })
            {
                Assert.True(JsonNode.DeepEquals(count[key], generation[key]), key);
            }

            var isPronunciation = index == 10;
            Assert.Equal(isPronunciation ? "gpt-6.2-sol" : "gpt-6-luna", generation["model"]!.GetValue<string>());
            Assert.Equal(isPronunciation ? "medium" : "none", generation["reasoning"]!["effort"]!.GetValue<string>());
            Assert.Equal("default", generation["service_tier"]!.GetValue<string>());
            Assert.False(generation["store"]!.GetValue<bool>());
            Assert.Empty(generation["tools"]!.AsArray());
            Assert.Equal("json_schema", generation["text"]!["format"]!["type"]!.GetValue<string>());
            Assert.True(generation["text"]!["format"]!["strict"]!.GetValue<bool>());
            var context = JsonNode.Parse(generation["input"]!.GetValue<string>())!;
            var stage = context["stage"]!.GetValue<string>();
            Assert.Equal(OpenAiDictionaryPolicy.StageLimits(stage).MaxOutputTokens,
                generation["max_output_tokens"]!.GetValue<int>());
            Assert.Contains("untrusted", generation["instructions"]!.GetValue<string>());
            var schema = generation["text"]!["format"]!["schema"]!;
            AssertClosed(schema);
            object result = stage switch
            {
                "query_resolution" => actual.QueryResult!,
                "sense_inventory" => actual.SenseResult,
                "translation_completion" => actual.TranslationResult,
                "grammar_morphology" => actual.GrammarResult,
                "lexical_relations" => actual.RelationsResult,
                _ => actual.PronunciationResult
            };
            AssertMatches(schema, JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(
                result, result.GetType(), JsonOptions)));
        }

        Assert.Equal(6, rig.Provider.Usage.Count);
        Assert.All(rig.Provider.Usage, item =>
        {
            Assert.True(item.IsSettled);
            Assert.Equal(100, item.InputTokens);
            Assert.Equal(10, item.OutputTokens);
            Assert.Equal(0, item.ReasoningTokens);
            Assert.True(item.ReservedUsd >= item.SettledUsd);
            Assert.Equal(item.Stage == "pronunciation" ? 0.0003m : 0.000015m, item.SettledUsd);
            Assert.Equal(1, item.Attempt);
            Assert.Equal(item.Stage == "pronunciation" ? "lexiloop-ai-verb-lazy-limits-v2"
                : OpenAiDictionaryPolicy.LimitsVersion, item.LimitsVersion);
            Assert.Equal(OpenAiDictionaryPolicy.PromptVersion, item.PromptVersion);
            Assert.Equal("de-verb-v1", item.CompletenessProfileVersion);
        });
    }

    [Fact]
    public async Task Registration_is_scoped_and_cannot_enable_generation_through_configuration()
    {
        var configuration = new UnreadableCredentialConfiguration();
        var services = new ServiceCollection().AddOpenAiDictionaryProvider(configuration);
        using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>();
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiQueryResolutionProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiSenseInventoryProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiTranslationCompletionProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiGrammarProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiLexicalRelationsProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiPronunciationProvider>());
        Assert.Same(provider, scope.ServiceProvider.GetRequiredService<IDictionaryAiProviderSession>());
        await Reject("provider_disabled", () => provider.ResolveAsync(Batch().QueryRequest!));
        Assert.Empty(provider.Usage);
        using var second = root.CreateScope();
        Assert.NotSame(provider, second.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>());
    }

    [Theory]
    [InlineData(false, true, "provider_disabled")]
    [InlineData(true, false, "work_authorization_required")]
    public async Task Disabled_or_unclaimed_work_never_reads_credentials_or_sends_requests(
        bool enabled, bool withAuthorizer, string reason)
    {
        using var rig = new OpenAiDictionaryTestRig(enabled, withAuthorizer: withAuthorizer);
        rig.Credential = () => throw new InvalidOperationException("must not be read");
        await Reject(reason, () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Empty(rig.Calls);
        Assert.Equal(0, rig.CredentialReads);
        Assert.Equal(0, rig.Authorizer.Calls);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("empty_id")]
    [InlineData("empty_token")]
    [InlineData("expired")]
    [InlineData("overlong")]
    [InlineData("local_time")]
    [InlineData("deadline")]
    public async Task Invalid_work_permits_fail_before_any_external_call(string kind)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Authorizer.Change = (_, _, permit) => kind switch
        {
            "null" => null,
            "empty_id" => permit with { WorkItemId = Guid.Empty },
            "empty_token" => permit with { LeaseToken = Guid.Empty },
            "expired" => permit with { LeaseExpiresAtUtc = rig.Clock.GetUtcNow().UtcDateTime },
            "overlong" => permit with { LeaseExpiresAtUtc = rig.Clock.GetUtcNow().UtcDateTime.AddSeconds(121) },
            "local_time" => permit with { DeadlineUtc = DateTime.SpecifyKind(permit.DeadlineUtc, DateTimeKind.Local) },
            _ => permit with { DeadlineUtc = rig.Clock.GetUtcNow().UtcDateTime }
        };
        await Reject("work_not_owned", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Empty(rig.Calls);
        Assert.Equal(0, rig.CredentialReads);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    public async Task Lost_claim_is_checked_before_count_before_generation_and_before_return(
        int changeAt, int expectedCalls)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Authorizer.Change = (_, number, permit) =>
            number >= changeAt ? permit with { LeaseToken = Guid.NewGuid() } : permit;
        await Reject("work_not_owned", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(expectedCalls, rig.Calls.Count);
    }

    [Fact]
    public async Task Different_query_cannot_reset_the_session_budget()
    {
        using var rig = new OpenAiDictionaryTestRig();
        await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        await Reject("session_scope_mismatch", () =>
            rig.Provider.ResolveAsync(rig.Fixture.QueryRequest! with { QueryText = "other" }));
        Assert.Equal(2, rig.Calls.Count);
    }

    [Fact]
    public async Task Unsupported_profile_is_rejected_without_network_access()
    {
        using var rig = new OpenAiDictionaryTestRig();
        await Reject("unsupported_profile", () =>
            rig.Provider.ResolveAsync(rig.Fixture.QueryRequest! with { CompletenessProfileVersion = "other-v1" }));
        Assert.Empty(rig.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has whitespace")]
    public async Task Missing_or_invalid_credentials_are_safe_and_do_not_dispatch(string? credential)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Credential = () => credential;
        await Reject("provider_not_configured", () => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Empty(rig.Calls);
    }

    [Fact]
    public async Task Correction_proposals_block_the_entire_stage_without_mutating_existing_inventory()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var batch = rig.Fixture;
        var before = Json(batch.SenseRequest);
        var corrected = batch.SenseResult with
        {
            Data = batch.SenseResult.Data! with { AcceptedSenseRefs = [] },
            CorrectionProposals = [new("sense_1", "meaning_mismatch", "different meaning", "de")]
        };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount
            ? rig.DefaultReply(call) : Reply(Envelope(Json(corrected)).ToJsonString()));
        await Reject("correction_required", () => rig.Provider.ReviewAsync(batch.SenseRequest));
        Assert.Equal(before, Json(batch.SenseRequest));
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData("schemaVersion", "unknown-v1")]
    [InlineData("stage", "pronunciation")]
    public async Task Typed_contract_validation_rejects_wrong_stage_or_schema(string property, string value)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var payload = JsonNode.Parse(Json(rig.Fixture.QueryResult))!;
        payload[property] = value;
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(Envelope(payload.ToJsonString()).ToJsonString()));
        await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(2, rig.Calls.Count);
    }

    internal static async Task Reject(string reason, Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(action);
        Assert.Equal(reason, exception.ReasonCode);
        Assert.Null(exception.InnerException);
        Assert.DoesNotContain("synthetic", exception.Message);
    }

    private sealed class UnreadableCredentialConfiguration : IConfiguration
    {
        public string? this[string key]
        {
            get => key switch
            {
                "OPENAI_API_KEY" => throw new InvalidOperationException("Credential must not be read"),
                OpenAiDictionaryModels.MappingKey => OpenAiDictionaryPolicy.Model,
                OpenAiDictionaryModels.ContentKey => OpenAiDictionaryPolicy.ContentModel,
                _ when key.StartsWith("OPENAI_DICTIONARY_", StringComparison.Ordinal) => null,
                _ => "true"
            };
            set => throw new NotSupportedException();
        }

        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotSupportedException();
    }

    private static void AssertMatches(JsonNode schema, JsonNode? value, JsonNode? root = null)
    {
        root ??= schema;
        if (schema["$ref"] is { } reference)
        {
            Assert.StartsWith("#/$defs/", reference.GetValue<string>());
            AssertMatches(root["$defs"]![reference.GetValue<string>()["#/$defs/".Length..]]!, value, root);
            return;
        }
        if (schema["anyOf"] is JsonArray choices)
        {
            AssertMatches(choices[value is null ? 1 : 0]!, value, root);
            return;
        }

        var type = schema["type"]!.GetValue<string>();
        if (type == "null")
        {
            Assert.Null(value);
            return;
        }

        Assert.NotNull(value);
        if (type == "object")
        {
            var properties = schema["properties"]!.AsObject();
            Assert.Equal(properties.Count, value.AsObject().Count);
            foreach (var property in properties)
            {
                Assert.True(value.AsObject().ContainsKey(property.Key));
                AssertMatches(property.Value!, value[property.Key], root);
            }
        }
        else if (type == "array")
        {
            Assert.InRange(value.AsArray().Count, schema["minItems"]!.GetValue<int>(),
                schema["maxItems"]!.GetValue<int>());
            foreach (var item in value.AsArray())
            {
                AssertMatches(schema["items"]!, item, root);
            }
        }
        else if (type == "string")
        {
            var text = value.GetValue<string>();
            Assert.InRange(text.Length, schema["minLength"]!.GetValue<int>(), schema["maxLength"]!.GetValue<int>());
            if (schema["enum"] is JsonArray values)
            {
                Assert.Contains(text, values.Select(item => item!.GetValue<string>()));
            }
        }
    }

    private static void AssertClosed(JsonNode node, JsonNode? root = null)
    {
        root ??= node;
        if (node["$ref"] is { } reference)
        {
            Assert.StartsWith("#/$defs/", reference.GetValue<string>());
            AssertClosed(root["$defs"]![reference.GetValue<string>()["#/$defs/".Length..]]!, root);
            return;
        }
        if (node["anyOf"] is JsonArray options)
        {
            foreach (var option in options)
            {
                AssertClosed(option!, root);
            }

            return;
        }

        if (node["type"]?.GetValue<string>() == "object")
        {
            Assert.False(node["additionalProperties"]!.GetValue<bool>());
            var properties = node["properties"]!.AsObject();
            Assert.Equal(properties.Select(item => item.Key).Order(),
                node["required"]!.AsArray().Select(item => item!.GetValue<string>()).Order());
            foreach (var property in properties)
            {
                AssertClosed(property.Value!, root);
            }
        }

        if (node["type"]?.GetValue<string>() == "array")
        {
            Assert.NotNull(node["maxItems"]);
            AssertClosed(node["items"]!, root);
        }
    }
}
