using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoreCoverageTests
{
    internal static DictionaryCoreCoverageRequest Request()
    {
        var context = OpenAiDictionaryTestRig.Batch().SenseRequest.ExistingData;
        return new(context.Lemma, "de", "de", "en", "de-verb-v1", context);
    }

    internal static DictionaryCoreCoverageResult Result(DictionaryCoreCoverageRequest request, bool additions = false) =>
        new(request.SchemaVersion, request.Stage, "completed",
            new("assessed", request.ExistingData.Senses.Select(sense => sense.Reference).ToArray(),
                additions ? [new("proposed_sense", new("einen Ort verlassen", "de", null, null, null))] : [],
                request.ExistingData.Senses.SelectMany(sense => sense.Translations).Select(item => item.Reference).ToArray(),
                additions ? [new("proposed_sense", "leave", "en", null, null,
                    new("leave", "verb", "word", [new("left", "preterite")]))] : []), [], null);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strict_roundtrip_accepts_explicit_empty_or_additive_assessment(bool additions)
    {
        var request = Request();
        var result = Result(request, additions);
        var contract = new DictionaryCoreCoverageContract();
        var actual = contract.ReadResponse(request, OpenAiDictionaryTestRig.Json(result));
        Assert.Equal("assessed", actual.Data!.AssessmentStatus);
        Assert.Equal(additions ? 1 : 0, actual.Data.NewSenses.Count);
        Assert.Equal(request.ExistingData.Senses.Count, actual.Data.AcceptedSenseRefs.Count);
    }

    [Theory]
    [InlineData("extra")]
    [InlineData("duplicate_property")]
    [InlineData("wrong_case")]
    [InlineData("missing_nullable")]
    [InlineData("wrong_schema")]
    [InlineData("wrong_stage")]
    [InlineData("unassessed")]
    [InlineData("missing_sense_accounting")]
    [InlineData("duplicate_accounting")]
    [InlineData("missing_translation_accounting")]
    [InlineData("uuid_reference")]
    [InlineData("reused_reference")]
    [InlineData("bad_reference")]
    [InlineData("missing_new_translation")]
    [InlineData("unknown_sense")]
    [InlineData("wrong_language")]
    [InlineData("duplicate_sense")]
    [InlineData("duplicate_translation")]
    [InlineData("wrong_type")]
    [InlineData("correction")]
    [InlineData("unsupported_target")]
    [InlineData("multiword_form")]
    public void Rejects_invalid_or_correction_bearing_assessment_as_a_whole(string scenario)
    {
        var request = Request();
        var root = JsonNode.Parse(OpenAiDictionaryTestRig.Json(Result(request, true)))!.AsObject();
        var data = root["data"]!.AsObject();
        switch (scenario)
        {
            case "extra": root["databaseId"] = Guid.NewGuid().ToString(); break;
            case "duplicate_property":
                Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageContract().ReadResponse(request,
                    root.ToJsonString().Replace("\"stage\":", "\"stage\":\"sense_inventory\",\"stage\":")));
                return;
            case "wrong_case": root["SchemaVersion"] = root["schemaVersion"]!.DeepClone(); root.Remove("schemaVersion"); break;
            case "missing_nullable": root.Remove("reasonCode"); break;
            case "wrong_schema": root["schemaVersion"] = DictionaryAiEnrichmentContract.SenseInventorySchemaVersion; break;
            case "wrong_stage": root["stage"] = "translation_completion"; break;
            case "unassessed": data["assessmentStatus"] = "uncertain"; break;
            case "missing_sense_accounting": data["acceptedSenseRefs"] = new JsonArray(); break;
            case "duplicate_accounting": data["acceptedSenseRefs"]!.AsArray().Add("sense_1"); break;
            case "missing_translation_accounting": data["acceptedTranslationRefs"] = new JsonArray(); break;
            case "uuid_reference": data["newSenses"]![0]!["reference"] = Guid.NewGuid().ToString(); break;
            case "reused_reference": data["newSenses"]![0]!["reference"] = "translation_1"; break;
            case "bad_reference": data["newSenses"]![0]!["reference"] = "bad ref"; break;
            case "missing_new_translation": data["newTranslations"] = new JsonArray(); break;
            case "unknown_sense": data["newTranslations"]![0]!["senseRef"] = "unknown"; break;
            case "wrong_language": data["newTranslations"]![0]!["translationLanguage"] = "de"; break;
            case "duplicate_sense": data["newSenses"]![0]!["sense"]!["definitionText"] = request.ExistingData.Senses[0].DefinitionText; break;
            case "duplicate_translation":
                data["newTranslations"]!.AsArray().Add(new JsonObject
                {
                    ["senseRef"] = "sense_1", ["translationText"] = "go", ["translationLanguage"] = "en",
                    ["usageNote"] = null, ["registerLabel"] = null, ["targetLookup"] = null
                });
                break;
            case "wrong_type": data["acceptedSenseRefs"] = 42; break;
            case "correction":
                root["correctionProposals"] = new JsonArray(new JsonObject
                {
                    ["targetRef"] = "sense_1", ["reasonCode"] = "meaning_mismatch",
                    ["proposedText"] = null, ["proposedLanguage"] = null
                });
                break;
            case "unsupported_target": data["newTranslations"]![0]!["targetLookup"]!["partOfSpeechCode"] = "unknown"; break;
            case "multiword_form": data["newTranslations"]![0]!["targetLookup"]!["forms"]![0]!["formText"] = "has left"; break;
        }

        Assert.Throws<DictionaryAiContractException>(() =>
            new DictionaryCoreCoverageContract().ReadResponse(request, root.ToJsonString()));
    }

    [Theory]
    [InlineData("language")]
    [InlineData("query")]
    [InlineData("profile")]
    [InlineData("pos")]
    [InlineData("empty")]
    [InlineData("senses")]
    [InlineData("translations")]
    [InlineData("query_length")]
    public void Request_validation_never_truncates_or_coerces_context(string scenario)
    {
        var request = Request();
        var context = request.ExistingData;
        request = scenario switch
        {
            "language" => request with { ReferenceLanguage = "de" },
            "query" => request with { QueryLanguage = "en" },
            "profile" => request with { CompletenessProfileVersion = "legacy-import-v1" },
            "pos" => request with { ExistingData = context with { PartOfSpeechCode = "noun" } },
            "empty" => request with { ExistingData = context with { Senses = [] } },
            "senses" => request with { ExistingData = context with { Senses = Enumerable.Range(0, 65)
                .Select(index => context.Senses[0] with { Reference = "sense_" + index, Translations = [] }).ToArray() } },
            "translations" => request with { ExistingData = context with { Senses = [context.Senses[0] with
                { Translations = Enumerable.Range(0, 9).Select(index =>
                    new DictionaryAiTranslationContext("translation_" + index, "text " + index, "en", null, null)).ToArray() }] } },
            _ => request with { QueryText = new string('a', 257), ExistingData = context with { Lemma = new string('a', 257) } }
        };
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageContract().ValidateRequest(request));
    }

    [Fact]
    public void Unknown_existing_definition_cannot_receive_a_successful_marker()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with
            { Senses = [request.ExistingData.Senses[0] with { DefinitionText = null }] } };
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryCoreCoverageContract().ValidateResult(request, Result(request)));
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("refused", "provider_refusal")]
    [InlineData("invalid_input", "invalid_stage_input")]
    public void Failure_envelopes_carry_no_successful_assessment(string status, string reason)
    {
        var request = Request();
        var result = new DictionaryCoreCoverageResult(request.SchemaVersion, request.Stage, status, null, [], reason);
        new DictionaryCoreCoverageContract().ValidateResult(request, result);
        Assert.Throws<DictionaryAiContractException>(() =>
            new DictionaryCoreCoverageContract().ValidateResult(request, result with { Data = Result(request).Data }));
    }

    [Fact]
    public async Task Adapter_uses_a_distinct_closed_counted_core_schema_and_versions()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        rig.Respond = (call, token) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(
                OpenAiDictionaryTestRig.Json(Result(request, true))).ToJsonString()));
        var result = await rig.Provider.AssessAsync(request);
        Assert.Single(result.Data!.NewSenses);
        Assert.Equal(2, rig.Calls.Count);
        var counted = JsonNode.Parse(rig.Calls[0].Body)!;
        var generated = JsonNode.Parse(rig.Calls[1].Body)!;
        foreach (var key in new[] { "input", "instructions", "text", "reasoning", "model", "tools" })
        {
            Assert.True(JsonNode.DeepEquals(counted[key], generated[key]));
        }

        Assert.Equal(16384, generated["max_output_tokens"]!.GetValue<int>());
        Assert.Contains("core coverage", generated["instructions"]!.GetValue<string>());
        Assert.False(generated["store"]!.GetValue<bool>());
        Assert.True(generated["text"]!["format"]!["strict"]!.GetValue<bool>());
        var schema = generated["text"]!["format"]!["schema"]!;
        AssertClosed(schema);
        Assert.Equal(DictionaryCoreCoverageContract.SchemaVersion,
            schema["properties"]!["schemaVersion"]!["enum"]![0]!.GetValue<string>());
        var usage = Assert.Single(rig.Provider.Usage);
        Assert.Equal(DictionaryCoreCoverageContract.PromptVersion, usage.PromptVersion);
        Assert.Equal(DictionaryCoreCoverageContract.LimitsVersion, usage.LimitsVersion);
        Assert.Equal(TimeSpan.FromSeconds(45), OpenAiDictionaryPolicy.StageLimits(request.Stage, request.SchemaVersion).Timeout);
        Assert.Equal(8192, OpenAiDictionaryPolicy.StageLimits(request.Stage).MaxOutputTokens);
    }

    [Fact]
    public async Task Background_adapter_deadline_is_not_the_synchronous_sixty_second_deadline()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = Request();
        rig.Respond = (call, token) =>
        {
            if (call.IsCount)
            {
                rig.Clock.Advance(70);
                return Task.FromResult(rig.DefaultReply(call));
            }

            return Task.FromResult(OpenAiDictionaryTestRig.Reply(
                OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(Result(request))).ToJsonString()));
        };
        Assert.Equal("completed", (await rig.Provider.AssessAsync(request)).Status);
    }

    [Fact]
    public async Task Disabled_adapter_does_not_read_credentials_or_send_any_call()
    {
        using var rig = new OpenAiDictionaryTestRig(enabled: false);
        rig.Credential = () => throw new InvalidOperationException("must not read");
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.AssessAsync(Request()));
        Assert.Equal("provider_disabled", exception.ReasonCode);
        Assert.Empty(rig.Calls);
        Assert.Equal(0, rig.CredentialReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scheduling_failure_or_timeout_does_not_suppress_a_usable_hit(bool timeout)
    {
        var scheduler = new Scheduler(timeout);
        var match = Match();
        var service = new DictionaryResolutionService(new Canonical([match]), new Clock(), new(256, "de-verb-v1"), coverage: scheduler);
        var result = await service.ResolveAsync(new(" gehen ", " DE ", " DE ", " EN "));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(match.Lexeme.Id, Assert.Single(result.Matches).Lexeme.Id);
        Assert.Equal(new("gehen", "de", "de", "en"), scheduler.Last);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    public async Task Invalid_or_missing_results_do_not_schedule(string text)
    {
        var scheduler = new Scheduler(false);
        var service = new DictionaryResolutionService(new Canonical([]), new Clock(), new(256, "de-verb-v1"), coverage: scheduler);
        await service.ResolveAsync(new(text, "de", "de", "en"));
        Assert.Null(scheduler.Last);
    }

    [Fact]
    public async Task Disabled_scheduler_and_processor_touch_no_store_or_provider()
    {
        var poison = new PoisonPorts();
        var service = new DictionaryCoreCoverageService(poison, poison, poison, new Clock(), new());
        await service.ScheduleAsync(new("gehen", "de", "de", "en"), [Match()], default);
        Assert.False(await service.ProcessNextAsync(default));
    }

    private static DictionaryResolutionMatchDto Match() =>
        new("headword", "gehen", [], new(Guid.NewGuid(), "gehen", "gehen", "de"),
            new(Guid.NewGuid(), Guid.NewGuid(), "verb", "Verb", "word", null, 0,
                [new(Guid.NewGuid(), "sich bewegen", null, null, null, 0,
                    [new(Guid.NewGuid(), "en", "go", "go", null, null, 0, false)], [])], [], [], [], [], [], []));

    private static void AssertClosed(JsonNode? node)
    {
        if (node is JsonObject value)
        {
            if (value["type"]?.ToString() == "object")
            {
                Assert.False(value["additionalProperties"]!.GetValue<bool>());
                Assert.Equal(value["properties"]!.AsObject().Count, value["required"]!.AsArray().Count);
            }

            foreach (var child in value)
            {
                AssertClosed(child.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array)
            {
                AssertClosed(child);
            }
        }
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }

    private sealed class Canonical(IReadOnlyList<DictionaryResolutionMatchDto> matches) : IDictionaryResolutionStore
    {
        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(DictionaryResolutionQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(matches);
    }

    private sealed class Scheduler(bool timeout) : IDictionaryCoreCoverageScheduler
    {
        internal DictionaryResolutionRequest? Last;
        public async Task ScheduleAsync(DictionaryResolutionRequest request, IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken cancellationToken)
        {
            Last = request;
            if (timeout)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            throw new InvalidOperationException("Synthetic queue unavailable.");
        }
    }

    private sealed class PoisonPorts : IDictionaryCoreCoverageStore, IDictionaryCoreCoverageProvider, IDictionaryAiRuntimeStore
    {
        public Task EnqueueAsync(IReadOnlyList<Guid> ids, CancellationToken token) => throw new InvalidOperationException();
        public Task<DictionaryAiStageWork?> AcquireNextAsync(DateTime deadline, CancellationToken token) => throw new InvalidOperationException();
        public Task CommitCoverageAsync(DictionaryAiStageWork work, DictionaryCoreCoverageResult result, int months, CancellationToken token) => throw new InvalidOperationException();
        public Task<DictionaryCoreCoverageResult> AssessAsync(DictionaryCoreCoverageRequest request, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
        public Task<IReadOnlyList<DictionaryAiQueryResolutionCandidate>> DiscoverAsync(DictionaryResolutionRequest request, CancellationToken token) => throw new InvalidOperationException();
        public Task<DictionaryAiStageWork?> AcquireAsync(DictionaryResolutionRequest request, DictionaryAiQueryResolutionCandidate? candidate, string stage, DateTime deadline, CancellationToken token) => throw new InvalidOperationException();
        public Task CommitAsync(DictionaryAiStageWork work, object result, CancellationToken token) => throw new InvalidOperationException();
        public Task FinishAsync(DictionaryAiStageWork work, string? failure, CancellationToken token) => throw new InvalidOperationException();
    }
}
