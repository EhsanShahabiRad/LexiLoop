using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCorrectionContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static readonly DictionaryCorrectionProvenance Provenance = new("fixture", "fixture-model", null, "prompt-v1", "limits-v1");

    [Theory]
    [InlineData("sense_inventory", false)]
    [InlineData("sense_inventory", true)]
    [InlineData("translation_completion", false)]
    [InlineData("translation_completion", true)]
    [InlineData("grammar_morphology", false)]
    [InlineData("grammar_morphology", true)]
    [InlineData("pronunciation", false)]
    [InlineData("pronunciation", true)]
    [InlineData("lexical_relations", false)]
    [InlineData("lexical_relations", true)]
    [InlineData("core_coverage", false)]
    [InlineData("core_coverage", true)]
    public void EverySupportedStageCanProduceValidatedNonExecutableReview(string operation, bool identity)
    {
        var (request, response) = Fixture(operation);
        if (identity)
        {
            request = DictionaryAiIdentityStageRequest.Create(request, new(DictionaryAiLexicalIdentity.Profile, "simple"));
            response = WithSchema(response, ((DictionaryAiIdentityStageRequest)request).SchemaVersion);
        }
        var work = Work(request);
        var outcome = new DictionaryCorrectionContract().ReadResponse(work,
            JsonSerializer.Serialize(response, response.GetType(), Json), Provenance, Guid.NewGuid());
        var review = Assert.IsType<DictionaryAiReviewRequired>(outcome);
        Assert.Single(review.Suggestions);
        Assert.Same(work, review.Work);
        using var payload = JsonDocument.Parse(DictionaryCorrectionContract.Payload(review.Suggestions));
        Assert.Empty(payload.RootElement.GetProperty("evidence").EnumerateArray());
        Assert.False(payload.RootElement.TryGetProperty("data", out _));
        if (operation is "grammar_morphology" or "pronunciation")
            Assert.Null(review.Suggestions[0].ProposedText);
        Assert.ThrowsAny<Exception>(() =>
        {
            if (operation == "core_coverage")
            {
                var core = (DictionaryCoreCoverageRequest)(request is DictionaryAiIdentityStageRequest wrapped ? wrapped.LegacyRequest : request);
                var semantic = identity ? DictionaryAiIdentityContract.SemanticResult(response) : response;
                new DictionaryCoreCoverageContract().ValidateResult(core, (DictionaryCoreCoverageResult)semantic);
            }
            else DictionaryAiRuntimeValidation.Validate(work, response);
        });
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("owner")]
    [InlineData("language")]
    [InlineData("reason")]
    [InlineData("addition")]
    [InlineData("accepted")]
    [InlineData("status")]
    [InlineData("schema")]
    [InlineData("missing")]
    [InlineData("unicode")]
    public void InvalidReviewNeverBecomesAValidatedCapture(string mutation)
    {
        var (request, response) = Fixture("sense_inventory");
        var node = JsonSerializer.SerializeToNode(response, response.GetType(), Json)!;
        var proposal = node["correctionProposals"]![0]!;
        var payload = mutation switch
        {
            "unknown" => AddUnknown(node),
            "duplicate" => JsonSerializer.Serialize(response, response.GetType(), Json).Replace("\"status\":\"completed\"",
                "\"status\":\"completed\",\"status\":\"completed\""),
            _ => string.Empty
        };
        if (mutation == "owner") proposal["targetRef"] = "foreign_sense";
        if (mutation == "language") proposal["proposedLanguage"] = "en";
        if (mutation == "reason") proposal["reasonCode"] = "approve_now";
        if (mutation == "addition") node["data"]!["newSenses"]!.AsArray().Add(new JsonObject
        {
            ["definitionText"] = "unsafe", ["definitionLanguage"] = "fr", ["usageNote"] = null,
            ["registerLabel"] = null, ["domainLabel"] = null
        });
        if (mutation == "accepted") node["data"]!["acceptedSenseRefs"]!.AsArray().Add("sense_1");
        if (mutation == "status") node["status"] = "uncertain";
        if (mutation == "schema") node["schemaVersion"] = "unknown";
        if (mutation == "missing") node.AsObject().Remove("correctionProposals");
        if (mutation == "unicode") proposal["proposedText"] = "bad\u0000text";
        if (payload.Length == 0) payload = node.ToJsonString();
        Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
            .ReadResponse(Work(request), payload, Provenance, Guid.NewGuid()));
    }

    [Fact]
    public void ProposedGrammarOrIpaTextCannotBeInvented()
    {
        foreach (var operation in new[] { "grammar_morphology", "pronunciation" })
        {
            var (request, response) = Fixture(operation);
            var node = JsonSerializer.SerializeToNode(response, response.GetType(), Json)!;
            node["correctionProposals"]![0]!["proposedText"] = "replacement";
            node["correctionProposals"]![0]!["proposedLanguage"] = "de";
            Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
                .ReadResponse(Work(request), node.ToJsonString(), Provenance, Guid.NewGuid()));
        }
    }

    [Fact]
    public void StageZeroAndOversizedCaptureAreRejected()
    {
        var batch = OpenAiDictionaryTestRig.Batch();
        Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
            .ReadResponse(Work(batch.QueryRequest!), OpenAiDictionaryTestRig.Json(batch.QueryResult!), Provenance, Guid.NewGuid()));
        var (request, response) = Fixture("sense_inventory");
        Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
            .ReadResponse(Work(request), new string('a', 262145), Provenance, Guid.NewGuid()));
        Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
            .Classify(Work(request), response, Provenance with { ProviderId = "unsafe provider" }, Guid.NewGuid()));
    }

    [Fact]
    public void CompleteBodyAccountingIsRequiredForCoverageReview()
    {
        var (request, response) = Fixture("core_coverage");
        var result = (DictionaryCoreCoverageResult)response;
        var invalid = result with { Data = result.Data! with { AcceptedTranslationRefs = [] } };
        Assert.IsType<DictionaryAiRejectedStage>(new DictionaryCorrectionContract()
            .Classify(Work(request), invalid, Provenance, Guid.NewGuid()));
    }

    [Fact]
    public async Task ReviewTransportRetainsStrictWireSchemaAndSettledUsageWithoutSecondGeneration()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var (request, response) = Fixture("sense_inventory");
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(response)).ToJsonString()));
        var outcome = await rig.Provider.ExecuteForReviewAsync(Work(request), CancellationToken.None);
        Assert.IsType<DictionaryAiReviewRequired>(outcome);
        Assert.Equal(2, rig.Calls.Count);
        Assert.Single(rig.Calls, call => !call.IsCount);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
        var schema = JsonNode.Parse(rig.Calls[0].Body)!["text"]!["format"]!["schema"]!;
        Assert.Contains("correctionProposals", schema.ToJsonString());
        Assert.DoesNotContain("captureId", schema.ToJsonString());
    }

    internal static (object Request, object Response) Fixture(string operation)
    {
        var batch = OpenAiDictionaryTestRig.Batch();
        return operation switch
        {
            "sense_inventory" => (batch.SenseRequest, batch.SenseResult with
            {
                Data = new([], []), CorrectionProposals = [new("sense_1", "meaning_mismatch", "sich fortbewegen", "de")]
            }),
            "translation_completion" => (batch.TranslationRequest, batch.TranslationResult with
            {
                Data = batch.TranslationResult.Data! with { AcceptedTranslationRefs = [] },
                CorrectionProposals = [new("translation_1", "translation_mismatch", "move", "en")]
            }),
            "grammar_morphology" => (batch.GrammarRequest, batch.GrammarResult with
            {
                Data = batch.GrammarResult.Data! with { AcceptedFormRefs = [] },
                CorrectionProposals = [new("form_1", "grammar_mismatch", null, null)]
            }),
            "pronunciation" => PronunciationFixture(batch),
            "lexical_relations" => RelationFixture(batch),
            "core_coverage" => (new DictionaryCoreCoverageRequest("gehen", "de", "de", "en", "de-verb-v1",
                batch.SenseRequest.ExistingData), new DictionaryCoreCoverageResult(DictionaryCoreCoverageContract.SchemaVersion,
                    "sense_inventory", "completed", new("assessed", [], [], ["translation_1"], []),
                    [new("sense_1", "meaning_mismatch", "sich fortbewegen", "de")], null)),
            _ => throw new ArgumentException(nameof(operation))
        };
    }

    internal static DictionaryAiStageWork Work(object request)
    {
        var node = JsonSerializer.SerializeToElement(request, request.GetType(), Json);
        var context = node.GetProperty("existingData");
        var owner = context.ValueKind == JsonValueKind.Object && context.TryGetProperty("lexeme", out var nested) ? nested : context;
        var lexemeRef = owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty("lexemeRef", out var reference)
            ? reference.GetString() : null;
        var scope = new DictionaryAiWorkScope(node.GetProperty("stage").GetString()!, node.GetProperty("schemaVersion").GetString()!,
            "de-verb-v1", node.GetProperty("queryText").GetString()!, node.GetProperty("queryLanguage").GetString()!,
            "de", "en", lexemeRef);
        return new(scope, new(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddSeconds(120), DateTime.UtcNow.AddMinutes(3)),
            request, Guid.NewGuid());
    }

    private static string AddUnknown(JsonNode node)
    {
        node["correctionProposals"]![0]!["confidence"] = 1;
        return node.ToJsonString();
    }

    private static object WithSchema(object response, string schema) => response switch
    {
        DictionaryAiSenseInventoryResult value => value with { SchemaVersion = schema },
        DictionaryAiTranslationCompletionResult value => value with { SchemaVersion = schema },
        DictionaryAiGrammarResult value => value with { SchemaVersion = schema },
        DictionaryAiPronunciationResult value => value with { SchemaVersion = schema },
        DictionaryAiLexicalRelationsResult value => value with { SchemaVersion = schema },
        DictionaryCoreCoverageResult value => value with { SchemaVersion = schema },
        _ => throw new ArgumentException(nameof(response))
    };

    private static (object, object) PronunciationFixture(DictionaryAiStageBatch batch)
    {
        var request = batch.PronunciationRequest with { ExistingData = batch.PronunciationRequest.ExistingData with
        {
            Pronunciations = [new("pronunciation_1", null, "gehen", "de", "[ˈɡeːən]", null, null)]
        }};
        return (request, batch.PronunciationResult with { Data = new([], []),
            CorrectionProposals = [new("pronunciation_1", "pronunciation_mismatch", null, null)] });
    }

    private static (object, object) RelationFixture(DictionaryAiStageBatch batch)
    {
        var request = batch.RelationsRequest with { ExistingData = batch.RelationsRequest.ExistingData with
        {
            Relations = [new("relation_1", "sense_1", "synonym", new("laufen", "de", null, null))]
        }};
        var result = batch.RelationsResult with
        {
            Data = new(batch.RelationsResult.Data!.Assessments.Select(item => item with { Additions = [] }).ToArray()),
            CorrectionProposals = [new("relation_1", "relation_mismatch", "schreiten", "de")]
        };
        return (request, result);
    }
}
