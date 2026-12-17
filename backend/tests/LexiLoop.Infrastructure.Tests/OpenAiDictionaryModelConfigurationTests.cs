using System.Reflection;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiDictionaryModelConfigurationTests
{
    [Fact]
    public void ConfigurationPrecedesEnvironmentAndBlankValuesRetainDefaults()
    {
        var configuration = Config(new()
        {
            [OpenAiDictionaryModels.MappingKey] = " gpt-6.2-sol ",
            [OpenAiDictionaryModels.ContentKey] = " "
        });
        var models = OpenAiDictionaryModels.FromConfiguration(configuration, key => key is OpenAiDictionaryModels.MappingKey or OpenAiDictionaryModels.ContentKey ? "gpt-6-luna" : null);
        Assert.Equal("gpt-6.2-sol", models.MappingModel);
        Assert.Equal("gpt-6.2-sol", models.ContentModel);
        var environment = OpenAiDictionaryModels.FromConfiguration(Config(), key => key is OpenAiDictionaryModels.MappingKey or OpenAiDictionaryModels.ContentKey ? "gpt-6-luna" : null);
        Assert.Equal("gpt-6-luna", environment.ContentModel);
        var defaults = OpenAiDictionaryModels.FromConfiguration(Config(), _ => null);
        Assert.Equal("gpt-6-luna", defaults.MappingModel);
        Assert.Equal("gpt-6.2-sol", defaults.ContentModel);
    }

    [Fact]
    public void RegistrationCapturesOneImmutableSelectionForAllScopes()
    {
        var configuration = Config(new()
        {
            [OpenAiDictionaryModels.MappingKey] = "gpt-6.2-sol",
            [OpenAiDictionaryModels.ContentKey] = "gpt-6-luna"
        });
        var services = new ServiceCollection().AddOpenAiDictionaryProvider(configuration);
        configuration[OpenAiDictionaryModels.ContentKey] = "unpriced-model";
        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var models = first.ServiceProvider.GetRequiredService<OpenAiDictionaryModels>();
        Assert.Same(models, second.ServiceProvider.GetRequiredService<OpenAiDictionaryModels>());
        Assert.Equal("gpt-6-luna", models.ContentModel);
    }

    [Theory]
    [InlineData(OpenAiDictionaryModels.MappingKey)]
    [InlineData(OpenAiDictionaryModels.ContentKey)]
    public void InvalidSettingFailsRegistrationWithoutEchoingTheValue(string key)
    {
        const string invalid = "synthetic private invalid value";
        var configuration = Config(new()
        {
            [OpenAiDictionaryModels.MappingKey] = "gpt-6-luna",
            [OpenAiDictionaryModels.ContentKey] = "gpt-6.2-sol",
            [key] = invalid
        });
        var services = new ServiceCollection();
        var error = Assert.Throws<InvalidOperationException>(() => services.AddOpenAiDictionaryProvider(configuration));
        Assert.Contains(key, error.Message);
        Assert.DoesNotContain(invalid, error.Message);
        Assert.DoesNotContain(services, item => item.ServiceType == typeof(OpenAiDictionaryTransport));
    }

    [Fact]
    public void ExplicitEvaluationProfilesDoNotInheritDevelopmentOverrides()
    {
        var services = new ServiceCollection();
        services.AddSingleton(OpenAiDictionaryModels.Default);
        services.AddOpenAiDictionaryProvider(Config(new()
        {
            [OpenAiDictionaryModels.MappingKey] = "unpriced-model",
            [OpenAiDictionaryModels.ContentKey] = "unpriced-model"
        }));
        using var provider = services.BuildServiceProvider();
        Assert.Same(OpenAiDictionaryModels.Default, provider.GetRequiredService<OpenAiDictionaryModels>());
    }

    [Theory]
    [InlineData("mapping")]
    [InlineData("core")]
    [InlineData("details")]
    public async Task ConfiguredCallsCountVerifyAndSettleUsingTheSelectedProfiles(string kind)
    {
        var models = new OpenAiDictionaryModels("gpt-6.2-sol", "gpt-6-luna");
        using var rig = new OpenAiDictionaryTestRig(models: models);
        object request = kind == "mapping"
            ? new DictionaryVerbOwnerResolutionRequest("geht", "de", "de", "en", "de-verb-v1")
            : kind == "core" ? TranslationDefinitionTests.CoreRequest() : TranslationDefinitionTests.Focus();
        object result = kind == "mapping"
            ? new DictionaryVerbResolutionResult(DictionaryLazyContract.ResolutionSchema, "query_resolution", "completed",
                new("word", [new("owner_1", "gehen", "verb", "word", "simple", "inflected_form",
                    new("geht", "inflected", null, null, null, null))]), [], null)
            : kind == "core" ? TranslationDefinitionTests.Core()
                : TranslationDefinitionTests.Details((DictionarySenseDetailsV3Request)request);
        var scope = new DictionaryAiWorkScope(kind == "details" ? "lexical_relations" : "query_resolution",
            kind == "mapping" ? DictionaryLazyContract.ResolutionSchema : kind == "core"
                ? DictionaryLazyContract.CoreV3Schema : DictionaryLazyContract.DetailsV3Schema,
            "de-verb-v1", kind == "mapping" ? "geht" : kind == "core" ? "machen" : "gehen", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        DictionaryReferenceDefinitionTests.Respond(rig, result);
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.Equal(4, rig.Calls.Count);
        for (var index = 0; index < 4; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generation = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            var sol = kind == "mapping" && index == 0;
            Assert.Equal(sol ? "gpt-6.2-sol" : "gpt-6-luna", count["model"]!.GetValue<string>());
            Assert.Equal(sol ? "medium" : "none", count["reasoning"]!["effort"]!.GetValue<string>());
            foreach (var field in new[] { "model", "reasoning", "input", "instructions", "text" })
                Assert.True(JsonNode.DeepEquals(count[field], generation[field]), field);
        }
        Assert.Equal(kind == "mapping" ? 0.0003m : 0.000015m, rig.Provider.Usage[0].SettledUsd);
        Assert.Equal(0.000015m, rig.Provider.Usage[1].SettledUsd);
        Assert.NotNull(work.CoreQualityApproval);
    }

    [Theory]
    [InlineData(DictionaryLazyContract.ResolutionSchema, "query_resolution", 20)]
    [InlineData(DictionaryLazyContract.CoreV3Schema, "query_resolution", 20)]
    [InlineData(DictionaryLazyContract.DetailsV3Schema, "lexical_relations", 20)]
    [InlineData(DictionaryLazyContract.GrammarSchema, "grammar_morphology", 45)]
    [InlineData(DictionaryAiPronunciationContract.SchemaVersion, "pronunciation", 20)]
    public void TimingFollowsThePhysicalProfileAndLegacyModelsRemainPinned(string schema, string stage, int lunaSeconds)
    {
        var luna = new OpenAiDictionaryModels("gpt-6-luna", "gpt-6-luna");
        var sol = new OpenAiDictionaryModels("gpt-6.2-sol", "gpt-6.2-sol");
        Assert.Equal(TimeSpan.FromSeconds(75), OpenAiDictionaryPolicy.StageLimits(stage, schema, models: sol).Timeout);
        Assert.Equal(TimeSpan.FromSeconds(lunaSeconds), OpenAiDictionaryPolicy.StageLimits(stage, schema, models: luna).Timeout);
        Assert.Equal(TimeSpan.FromSeconds(20), OpenAiDictionaryPolicy.StageLimits(
            "query_resolution", DictionaryLazyContract.CoreSchema, models: sol).Timeout);
    }

    [Fact]
    public async Task LegacyGenericGenerationKeepsItsHistoricalModelDespiteOverrides()
    {
        using var rig = new OpenAiDictionaryTestRig(models: new("gpt-6.2-sol", "gpt-6.2-sol"));
        await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        Assert.Equal(2, rig.Calls.Count);
        var usage = Assert.Single(rig.Provider.Usage);
        Assert.Equal("gpt-6-luna", usage.Model);
        Assert.Equal(0.000015m, usage.SettledUsd);
    }

    [Theory]
    [InlineData("gpt-6-luna")]
    [InlineData("gpt-6.2-sol")]
    public async Task PersistedContextAndSourceBindTheConfiguredModels(string content)
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new LexiLoopDbContext(options);
        db.Languages.AddRange(new Language("de", "German"), new Language("en", "English"));
        await db.SaveChangesAsync();
        var models = new OpenAiDictionaryModels("gpt-6.2-sol", content);
        var store = new EfDictionaryAiRuntimeStore(options, new SystemDateTimeProvider(), dictionaryModels: models);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var context = typeof(EfDictionaryAiRuntimeStore).GetMethod("QueryContextAsync", flags)!;
        var json = JsonNode.Parse(await (Task<string>)context.Invoke(store,
            [db, new DictionaryResolutionRequest("machen", "de", "de", "en"), CancellationToken.None])!)!;
        Assert.Equal("gpt-6.2-sol", json["query"]!["mappingModel"]!["model"]!.GetValue<string>());
        Assert.Equal(content, json["query"]!["contentModel"]!["model"]!.GetValue<string>());
        var previous = new EfDictionaryAiRuntimeStore(options, new SystemDateTimeProvider());
        var previousJson = await (Task<string>)context.Invoke(previous,
            [db, new DictionaryResolutionRequest("machen", "de", "de", "en"), CancellationToken.None])!;
        Assert.False(JsonNode.DeepEquals(json, JsonNode.Parse(previousJson)));
        using var rig = new OpenAiDictionaryTestRig(models: models);
        var work = await rig.WorkAsync(TranslationDefinitionTests.CoreRequest());
        var source = await (Task<DictionarySource>)typeof(EfDictionaryAiRuntimeStore).GetMethod("SourceAsync", flags)!
            .Invoke(store, [db, work, CancellationToken.None])!;
        Assert.Contains(content, source.Version);
        var attribution = JsonNode.Parse(source.Attribution!)!;
        Assert.Equal(content, attribution["model"]!.GetValue<string>());
        Assert.Equal(content == "gpt-6.2-sol" ? "medium" : "none",
            attribution["reasoningEffort"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("mapping")]
    [InlineData("core")]
    public async Task CustomModelsUseRoleSettingsExactResponseBindingsAndActualRunPrices(string kind)
    {
        var values = CustomSettings();
        values["OPENAI_DICTIONARY_MAPPING_RESPONSE_MODEL"] = "synthetic-open-model-snapshot";
        values["OPENAI_DICTIONARY_CONTENT_RESPONSE_MODEL"] = "synthetic-open-model-snapshot";
        var models = OpenAiDictionaryModels.FromConfiguration(Config(values), _ => null);
        using var run = new OpenAiDictionaryRunBudget(1m);
        using var rig = new OpenAiDictionaryTestRig(models: models, runBudget: run, enforceCostLimits: false);
        object request = kind == "mapping"
            ? new DictionaryVerbOwnerResolutionRequest("geht", "de", "de", "en", "de-verb-v1")
            : TranslationDefinitionTests.CoreRequest();
        object result = kind == "mapping"
            ? new DictionaryVerbResolutionResult(DictionaryLazyContract.ResolutionSchema, "query_resolution", "completed",
                new("word", [new("owner_1", "gehen", "verb", "word", "simple", "inflected_form",
                    new("geht", "inflected", null, null, null, null))]), [], null)
            : TranslationDefinitionTests.Core();
        var scope = new DictionaryAiWorkScope("query_resolution", kind == "mapping"
            ? DictionaryLazyContract.ResolutionSchema : DictionaryLazyContract.CoreV3Schema,
            "de-verb-v1", kind == "mapping" ? "geht" : "machen", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        DictionaryReferenceDefinitionTests.Respond(rig, result);
        var respond = rig.Respond!;
        async Task<System.Net.Http.HttpResponseMessage> WithSnapshot(OpenAiDictionaryTestRig.CapturedRequest call,
            CancellationToken token, bool quality)
        {
            var reply = quality ? rig.DefaultQualityReply(call) : await respond(call, token);
            if (call.IsCount) return reply;
            var envelope = JsonNode.Parse(await reply.Content.ReadAsStringAsync(token))!;
            envelope["model"] = "synthetic-open-model-snapshot";
            reply.Content.Dispose();
            reply.Content = new StringContent(envelope.ToJsonString());
            return reply;
        }
        rig.Respond = (call, token) => WithSnapshot(call, token, false);
        rig.QualityRespond = (call, token) => WithSnapshot(call, token, true);
        await rig.Provider.ExecuteLazyAsync(work, default);
        Assert.Equal(4, rig.Calls.Count);
        for (var index = 0; index < 4; index += 2)
        {
            var count = JsonNode.Parse(rig.Calls[index].Body)!;
            var generation = JsonNode.Parse(rig.Calls[index + 1].Body)!;
            var mapping = kind == "mapping" && index == 0;
            Assert.Equal("synthetic-open-model", count["model"]!.GetValue<string>());
            if (mapping) Assert.False(count.AsObject().ContainsKey("reasoning"));
            else Assert.Equal("high", count["reasoning"]!["effort"]!.GetValue<string>());
            Assert.Equal(mapping ? 5000 : 6000, generation["max_output_tokens"]!.GetValue<int>());
            Assert.False(generation.AsObject().ContainsKey("prompt_cache_options"));
            foreach (var field in new[] { "model", "reasoning", "input", "instructions", "text" })
                Assert.True(JsonNode.DeepEquals(count[field], generation[field]), field);
        }
        Assert.Equal(kind == "mapping" ? 0.00037m : 0.00101m, rig.Provider.Usage[0].SettledUsd);
        Assert.Equal(0.00101m, rig.Provider.Usage[1].SettledUsd);
        Assert.Equal(rig.Provider.Usage.Sum(item => item.SettledUsd!.Value), run.Current.SettledUsd);
        Assert.Equal(0, run.Current.PendingReservations);
        Assert.Equal(TimeSpan.FromSeconds(35), OpenAiDictionaryPolicy.StageLimits("query_resolution",
            DictionaryLazyContract.ResolutionSchema, models: models).Timeout);
        Assert.Equal(TimeSpan.FromSeconds(65), OpenAiDictionaryPolicy.StageLimits("query_resolution",
            DictionaryLazyContract.ResolutionSchema, true, models).Timeout);
    }

    [Theory]
    [InlineData("REASONING_EFFORT", "invalid")]
    [InlineData("INPUT_USD_PER_MILLION_TOKENS", "")]
    [InlineData("OUTPUT_USD_PER_MILLION_TOKENS", "-1")]
    [InlineData("INPUT_USD_PER_MILLION_TOKENS", "0")]
    [InlineData("INPUT_USD_PER_MILLION_TOKENS", "1,25")]
    [InlineData("INPUT_USD_PER_MILLION_TOKENS", "0.0000000000000000000000000001")]
    [InlineData("TIMEOUT_SECONDS", "181")]
    [InlineData("TIMEOUT_SECONDS", "0")]
    [InlineData("MAX_OUTPUT_TOKENS", "16385")]
    [InlineData("SEND_PROMPT_CACHE_OPTIONS", "invalid")]
    [InlineData("RESPONSE_MODEL", "invalid model")]
    public void InvalidCustomSettingsFailEarlyWithoutEchoingTheirValue(string suffix, string value)
    {
        var values = CustomSettings();
        var key = "OPENAI_DICTIONARY_CONTENT_" + suffix;
        values[key] = value;
        var error = Assert.Throws<InvalidOperationException>(() =>
            OpenAiDictionaryModels.FromConfiguration(Config(values), _ => null));
        Assert.Contains(key, error.Message);
        Assert.DoesNotContain("synthetic-open-model", error.Message);
    }

    [Fact]
    public async Task ProfileChangesInvalidateContextAndCreateDistinctSourcesWithoutRepricingHistory()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new LexiLoopDbContext(options);
        db.Languages.AddRange(new Language("de", "German"), new Language("en", "English"));
        await db.SaveChangesAsync();
        var values = CustomSettings();
        var original = OpenAiDictionaryModels.FromConfiguration(Config(values), _ => null);
        var first = new EfDictionaryAiRuntimeStore(options, new SystemDateTimeProvider(), dictionaryModels: original);
        values["OPENAI_DICTIONARY_CONTENT_INPUT_USD_PER_MILLION_TOKENS"] = "12";
        var changed = new EfDictionaryAiRuntimeStore(options, new SystemDateTimeProvider(),
            dictionaryModels: OpenAiDictionaryModels.FromConfiguration(Config(values), _ => null));
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var context = typeof(EfDictionaryAiRuntimeStore).GetMethod("QueryContextAsync", flags)!;
        var args = new object[] { db, new DictionaryResolutionRequest("machen", "de", "de", "en"), CancellationToken.None };
        var oldJson = await (Task<string>)context.Invoke(first, args)!;
        var newJson = await (Task<string>)context.Invoke(changed, args)!;
        Assert.False(JsonNode.DeepEquals(JsonNode.Parse(oldJson), JsonNode.Parse(newJson)));
        using var rig = new OpenAiDictionaryTestRig(models: original);
        var work = await rig.WorkAsync(TranslationDefinitionTests.CoreRequest());
        var source = typeof(EfDictionaryAiRuntimeStore).GetMethod("SourceAsync", flags)!;
        var oldSource = await (Task<DictionarySource>)source.Invoke(first, [db, work, CancellationToken.None])!;
        await db.SaveChangesAsync();
        var newSource = await (Task<DictionarySource>)source.Invoke(changed, [db, work, CancellationToken.None])!;
        Assert.NotEqual(oldSource.Version, newSource.Version);
        Assert.Equal(0.000009m, JsonNode.Parse(oldSource.Attribution!)!["modelProfile"]!["inputUsdPerToken"]!.GetValue<decimal>());
        Assert.Equal(0.000012m, JsonNode.Parse(newSource.Attribution!)!["modelProfile"]!["inputUsdPerToken"]!.GetValue<decimal>());
    }

    internal static Dictionary<string, string?> CustomSettings()
    {
        var values = new Dictionary<string, string?>();
        foreach (var role in new[] { "MAPPING", "CONTENT" })
        {
            var prefix = "OPENAI_DICTIONARY_" + role;
            var mapping = role == "MAPPING";
            values[prefix + "_MODEL"] = "synthetic-open-model";
            values[prefix + "_REASONING_EFFORT"] = mapping ? "omit" : "high";
            values[prefix + "_INPUT_USD_PER_MILLION_TOKENS"] = mapping ? "3" : "9";
            values[prefix + "_OUTPUT_USD_PER_MILLION_TOKENS"] = mapping ? "7" : "11";
            values[prefix + "_TIMEOUT_SECONDS"] = mapping ? "35" : "65";
            values[prefix + "_MAX_OUTPUT_TOKENS"] = mapping ? "5000" : "6000";
            values[prefix + "_SEND_PROMPT_CACHE_OPTIONS"] = "false";
        }
        return values;
    }

    private static IConfigurationRoot Config(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? []).Build();
}
