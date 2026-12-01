using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using LexiLoop.Infrastructure;
using LexiLoop.Application.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiIdentityContractTests
{
    private readonly DictionaryAiIdentityContract contract = new();

    [Theory]
    [InlineData("umfahren")]
    [InlineData("übersetzen")]
    public void Same_spelling_variants_are_distinct_candidates(string lemma)
    {
        var request = IdentityTestData.Query(lemma);
        var result = IdentityTestData.QueryResult(request);
        contract.ValidateResult(request, result);
        Assert.Equal(Json(result), Json(contract.ReadResponse(request, Json(result))));
    }

    [Theory]
    [InlineData("simple")]
    [InlineData("separable_prefix_stress")]
    [InlineData("inseparable_stem_stress")]
    public void Approved_profile_has_only_explicit_variants(string variant) =>
        new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, variant).Validate();

    [Theory]
    [InlineData("candidate_ref")]
    [InlineData("duplicate_identity")]
    [InlineData("unknown_ref")]
    [InlineData("wrong_owner")]
    [InlineData("null_identity")]
    [InlineData("unknown_profile")]
    [InlineData("unknown_variant")]
    [InlineData("unknown_sibling")]
    [InlineData("known_as_new")]
    [InlineData("same_code_siblings")]
    [InlineData("wrong_schema")]
    [InlineData("wrong_stage")]
    [InlineData("uuid_reference")]
    [InlineData("duplicate_match_dimension")]
    public void Invalid_identity_or_reference_cannot_bypass_ownership(string failure)
    {
        var request = IdentityTestData.Query("umfahren");
        var result = IdentityTestData.QueryResult(request);
        var candidate = result.Data!.Candidates[0];
        switch (failure)
        {
            case "candidate_ref": result = result with { Data = result.Data with
                { Candidates = [candidate, result.Data.Candidates[1] with { CandidateRef = candidate.CandidateRef }] } }; break;
            case "duplicate_identity": result = result with { Data = result.Data with
                { Candidates = [candidate, candidate with { CandidateRef = "different_ref" }] } }; break;
            case "unknown_ref": candidate = candidate with { ExistingLexemeRef = "other_request_owner" }; break;
            case "wrong_owner":
                request = request with { ExistingData = [new("known_owner", "umfahren", "verb", "word", IdentityTestData.Inseparable)] };
                candidate = candidate with { ExistingLexemeRef = "known_owner" }; break;
            case "null_identity": candidate = candidate with { LexicalIdentity = null }; break;
            case "unknown_profile": candidate = candidate with { LexicalIdentity = new("other-v1", "simple") }; break;
            case "unknown_variant": candidate = candidate with { LexicalIdentity = new(DictionaryAiLexicalIdentity.Profile, "unknown") }; break;
            case "unknown_sibling": request = request with { ExistingData = [new("known_owner", "umfahren", "verb", "word", null)] }; break;
            case "known_as_new": request = request with { ExistingData = [new("known_owner", "umfahren", "verb", "word", candidate.LexicalIdentity)] }; break;
            case "same_code_siblings":
                request = request with { ExistingData = [new("first_owner", "umfahren", "verb", "word", candidate.LexicalIdentity),
                    new("second_owner", "umfahren", "verb", "word", candidate.LexicalIdentity)] };
                candidate = candidate with { ExistingLexemeRef = "first_owner" }; break;
            case "wrong_schema": result = result with { SchemaVersion = DictionaryAiQueryResolutionContract.SchemaVersion }; break;
            case "wrong_stage": result = result with { Stage = "sense_inventory" }; break;
            case "uuid_reference": candidate = candidate with { CandidateRef = Guid.NewGuid().ToString() }; break;
            case "duplicate_match_dimension": result = result with { Data = result.Data with
                { Candidates = [candidate, candidate with { CandidateRef = "second", MatchType = "inflected_form" }] } }; break;
        }
        if (failure is not ("candidate_ref" or "duplicate_identity" or "duplicate_match_dimension"))
            result = result with { Data = result.Data with { Candidates = [candidate] } };
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, result));
    }

    [Fact]
    public void Known_sibling_references_are_reused_without_spelling_deduplication()
    {
        var request = IdentityTestData.Query("umfahren") with
        {
            ExistingData = [new("first_owner", "umfahren", "verb", "word", IdentityTestData.Separable),
                new("second_owner", "umfahren", "verb", "word", IdentityTestData.Inseparable)]
        };
        var result = IdentityTestData.QueryResult(request);
        result = result with { Data = result.Data! with { Candidates = [
            result.Data.Candidates[0] with { ExistingLexemeRef = "first_owner" },
            result.Data.Candidates[1] with { ExistingLexemeRef = "second_owner" }] } };
        contract.ValidateResult(request, result);
    }

    [Theory]
    [InlineData("candidateRef")]
    [InlineData("existingLexemeRef")]
    [InlineData("lexicalIdentity")]
    public void Required_nullable_or_nonnullable_identity_fields_cannot_be_omitted(string member)
    {
        var request = IdentityTestData.Query("umfahren");
        var json = JsonSerializer.SerializeToNode(IdentityTestData.QueryResult(request), JsonOptions)!;
        json["data"]!["candidates"]![0]!.AsObject().Remove(member);
        Assert.Throws<DictionaryAiContractException>(() => contract.ReadResponse(request, json.ToJsonString()));
    }

    [Theory]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("identity_extra")]
    public void Strict_v2_reader_rejects_unknown_and_duplicate_properties(string failure)
    {
        var request = IdentityTestData.Query("umfahren");
        var json = Json(IdentityTestData.QueryResult(request));
        if (failure == "duplicate") json = json.Replace("\"candidateRef\":", "\"candidateRef\":\"other\",\"candidateRef\":");
        else
        {
            var node = JsonNode.Parse(json)!;
            if (failure == "identity_extra") node["data"]!["candidates"]![0]!["lexicalIdentity"]!["backendId"] = "forged";
            else node["extra"] = true;
            json = node.ToJsonString();
        }
        Assert.Throws<DictionaryAiContractException>(() => contract.ReadResponse(request, json));
    }

    [Fact]
    public void Unsupported_POS_is_preserved_instead_of_coerced_to_a_verb()
    {
        var request = IdentityTestData.Query("umfahren");
        var result = IdentityTestData.QueryResult(request);
        result = result with { Data = result.Data! with { Candidates = [
            .. result.Data.Candidates, new("Umfahren", "noun", "word", "headword", "umfahren", "noun_candidate", null, null)] } };
        contract.ValidateResult(request, result);
    }

    [Fact]
    public void Known_unsupported_POS_retains_its_exact_reference_without_a_verb_identity()
    {
        var request = IdentityTestData.Query("umfahren") with
        {
            ExistingData = [new("noun_owner", "Umfahren", "noun", "word", null)]
        };
        var result = IdentityTestData.QueryResult(request);
        result = result with { Data = result.Data! with { Candidates = [
            new("Umfahren", "noun", "word", "headword", "umfahren", "noun_candidate", "noun_owner", null)] } };
        contract.ValidateResult(request, result);
    }

    [Fact]
    public void Supplied_sibling_context_is_bounded_without_truncation()
    {
        var request = IdentityTestData.Query("umfahren") with { ExistingData = Enumerable.Range(0, 17)
            .Select(index => new DictionaryAiIdentityExistingLexeme("owner_" + index, "umfahren", "verb", "word", null)).ToArray() };
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateRequest(request));
    }

    [Theory]
    [MemberData(nameof(IdentityTestData.Stages), MemberType = typeof(IdentityTestData))]
    public void All_identity_stage_versions_validate_and_reject_a_v1_envelope(string stage)
    {
        var (request, result) = IdentityTestData.Stage(stage);
        contract.ValidateResult(request, result);
        contract.ReadResponse(request, JsonSerializer.Serialize(result, result.GetType(), JsonOptions));
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request,
            DictionaryAiIdentityContract.SemanticResult(result)));
    }

    [Theory]
    [MemberData(nameof(IdentityTestData.Stages), MemberType = typeof(IdentityTestData))]
    public void Identity_context_is_not_detached_from_the_selected_owner(string stage)
    {
        var (request, result) = IdentityTestData.Stage(stage);
        var data = JsonNode.Parse(request.ExistingData.GetRawText())!;
        var owner = stage is "grammar_morphology" or "lexical_relations" or "pronunciation" ? data["lexeme"]! : data;
        owner["lexicalIdentity"]!["variantCode"] = "separable_prefix_stress";
        var altered = request with { ExistingData = JsonSerializer.SerializeToElement(data, JsonOptions) };
        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(altered, result));
    }

    [Theory]
    [MemberData(nameof(IdentityTestData.Stages), MemberType = typeof(IdentityTestData))]
    public async Task Adapter_counts_and_dispatches_the_v2_context_with_unchanged_safety_limits(string stage)
    {
        using var rig = new OpenAiDictionaryTestRig();
        var (request, result) = IdentityTestData.Stage(stage);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(Envelope(JsonSerializer.Serialize(result, result.GetType(), JsonOptions)).ToJsonString()));
        await rig.Provider.ExecuteAsync(request);
        Assert.Equal(2, rig.Calls.Count);
        using var generation = JsonDocument.Parse(rig.Calls[1].Body);
        Assert.False(generation.RootElement.GetProperty("store").GetBoolean());
        Assert.Empty(generation.RootElement.GetProperty("tools").EnumerateArray());
        Assert.Contains("identity-aware v2", generation.RootElement.GetProperty("instructions").GetString());
        using var input = JsonDocument.Parse(generation.RootElement.GetProperty("input").GetString()!);
        Assert.Equal(request.SchemaVersion, input.RootElement.GetProperty("schemaVersion").GetString());
        Assert.False(input.RootElement.TryGetProperty("legacyRequest", out _));
        Assert.Equal(request.ExistingData.GetRawText(), input.RootElement.GetProperty("existingData").GetRawText());
        var usage = Assert.Single(rig.Provider.Usage);
        Assert.Equal(stage == "coverage" ? DictionaryAiIdentityContract.CoveragePrompt : DictionaryAiIdentityContract.PromptVersion,
            usage.PromptVersion);
    }

    [Fact]
    public async Task Query_transport_schema_carries_identity_and_never_falls_back_to_v1()
    {
        using var rig = new OpenAiDictionaryTestRig();
        var request = IdentityTestData.Query("umfahren");
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(Envelope(Json(IdentityTestData.QueryResult(request))).ToJsonString()));
        await rig.Provider.ResolveAsync(request);
        using var body = JsonDocument.Parse(rig.Calls[1].Body);
        var schema = body.RootElement.GetProperty("text").GetProperty("format").GetProperty("schema").GetRawText();
        Assert.Contains("candidateRef", schema);
        Assert.Contains("existingLexemeRef", schema);
        Assert.Contains("variantCode", schema);
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            rig.Provider.ResolveAsync(rig.Fixture.QueryRequest! with { QueryText = "umfahren", QueryLanguage = "de" }));
        Assert.Equal("session_scope_mismatch", exception.ReasonCode);
    }

    [Fact]
    public async Task Production_composition_selects_v2_but_does_not_enable_any_AI_gate()
    {
        var rootPath = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.False(File.Exists(Path.Combine(rootPath, ".env")));
        Assert.False(File.Exists(Path.Combine(rootPath, "backend", ".env")));
        var configuration = new OfflineConfiguration();
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddInfrastructure(configuration, rootPath);
        using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();
        var runtime = scope.ServiceProvider.GetRequiredService<DictionaryAiRuntimePolicy>();
        var coverage = scope.ServiceProvider.GetRequiredService<DictionaryCoreCoveragePolicy>();
        Assert.False(runtime.Enabled); Assert.Equal("v2", runtime.ProtocolVersion);
        Assert.False(coverage.Enabled); Assert.Equal("v2", coverage.ProtocolVersion);
        var provider = scope.ServiceProvider.GetRequiredService<IDictionaryAiIdentityProvider>();
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            provider.ResolveAsync(IdentityTestData.Query("umfahren")));
        Assert.Equal("provider_disabled", exception.ReasonCode);
    }

    [Fact]
    public void A_verb_identity_cannot_be_attached_to_a_noun_stage()
    {
        var request = Batch().SenseRequest with
        {
            ExistingData = Batch().SenseRequest.ExistingData with { PartOfSpeechCode = "noun" }
        };
        Assert.Throws<DictionaryAiContractException>(() =>
            contract.ValidateRequest(DictionaryAiIdentityStageRequest.Create(request, IdentityTestData.Simple)));
    }

    [Fact]
    public void Grammar_cannot_contradict_the_selected_identity()
    {
        var (request, result) = IdentityTestData.Stage("grammar_morphology");
        var grammar = (DictionaryAiGrammarResult)result;
        grammar = grammar with { Data = grammar.Data! with { Additions = grammar.Data.Additions with
            { Classification = [.. grammar.Data.Additions.Classification, new("separability", "known", ["separable"], null)] } } };
        var exception = Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(request, grammar));
        Assert.Equal("identity_conflict", exception.ReasonCode);
    }

    [Theory]
    [MemberData(nameof(IdentityTestData.Stages), MemberType = typeof(IdentityTestData))]
    public void Every_stage_keeps_strict_unknown_member_rejection(string stage)
    {
        var (request, result) = IdentityTestData.Stage(stage);
        var payload = JsonSerializer.SerializeToNode(result, result.GetType(), JsonOptions)!;
        payload["backendId"] = "forged";
        Assert.Throws<DictionaryAiContractException>(() => contract.ReadResponse(request, payload.ToJsonString()));
    }

    [Theory]
    [InlineData("project_spend_limit_exceeded")]
    [InlineData("organization_spend_limit_exceeded")]
    [InlineData("organization_usage_limit_exceeded")]
    [InlineData("credit_balance_exhausted")]
    public async Task V2_billing_failure_retains_reservation_and_suspends_new_scopes(string code)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call)
            : Reply(JsonSerializer.Serialize(new { error = new { code } }), 429));
        var exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            rig.Provider.ResolveAsync(IdentityTestData.Query("umfahren")));
        Assert.Equal("provider_unavailable", exception.ReasonCode);
        Assert.Equal(2, rig.Calls.Count);
        Assert.False(Assert.Single(rig.Provider.Usage).IsSettled);
        using var other = new OpenAiDictionaryTestRig(limiter: rig.Limiter);
        exception = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
            other.Provider.ResolveAsync(IdentityTestData.Query("umfahren")));
        Assert.Equal("provider_suspended", exception.ReasonCode);
        Assert.Empty(other.Calls);
        Assert.Equal(0, other.CredentialReads);
    }


    private sealed class OfflineConfiguration(string path = "") : IConfigurationSection
    {
        public string Key => path.Split(':').Last();
        public string Path => path;
        public string? Value { get => this[""]; set => throw new NotSupportedException(); }
        public string? this[string key]
        {
            get
            {
                var fullKey = string.IsNullOrEmpty(path) ? key : string.IsNullOrEmpty(key) ? path : path + ":" + key;
                if (fullKey == "OPENAI_API_KEY") throw new InvalidOperationException("Credential must not be read.");
                return fullKey == "ConnectionStrings:LexiLoopDb"
                    ? "Host=127.0.0.1;Port=1;Database=identity_offline;Username=synthetic" : null;
            }
            set => throw new NotSupportedException();
        }
        public IConfigurationSection GetSection(string key) => new OfflineConfiguration(
            string.IsNullOrEmpty(path) ? key : path + ":" + key);
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotSupportedException();
    }

    [Fact]
    public void Batch_preserves_identity_in_addition_to_all_existing_child_handoffs()
    {
        var batch = IdentityTestData.IdentityBatch();
        new DictionaryAiIdentityStageBatchContract().Validate(batch);
        var wrong = batch.GrammarRequest with { LexicalIdentity = IdentityTestData.Separable };
        Assert.Throws<DictionaryAiContractException>(() =>
            new DictionaryAiIdentityStageBatchContract().Validate(batch with { GrammarRequest = wrong }));
    }
}

public static class IdentityTestData
{
    internal static readonly DictionaryAiLexicalIdentity Simple = new(DictionaryAiLexicalIdentity.Profile, "simple");
    internal static readonly DictionaryAiLexicalIdentity Separable = new(DictionaryAiLexicalIdentity.Profile, "separable_prefix_stress");
    internal static readonly DictionaryAiLexicalIdentity Inseparable = new(DictionaryAiLexicalIdentity.Profile, "inseparable_stem_stress");

    public static IEnumerable<object[]> Stages() =>
        new[] { "sense_inventory", "translation_completion", "grammar_morphology",
            "lexical_relations", "pronunciation", "coverage" }.Select(stage => new object[] { stage });

    internal static DictionaryAiIdentityQueryRequest Query(string lemma) => new(lemma, "de", "de", "en", "de-verb-v1", []);

    internal static DictionaryAiIdentityQueryResult QueryResult(DictionaryAiIdentityQueryRequest request) =>
        new(request.SchemaVersion, request.Stage, "completed", new("word",
            [new(request.QueryText, "verb", "word", "headword", request.QueryText, "separable", null, Separable),
                new(request.QueryText, "verb", "word", "headword", request.QueryText, "inseparable", null, Inseparable)]), [], null);

    internal static (DictionaryAiIdentityStageRequest Request, object Result) Stage(string stage)
    {
        var batch = Batch();
        object request = stage switch
        {
            "sense_inventory" => batch.SenseRequest, "translation_completion" => batch.TranslationRequest,
            "grammar_morphology" => batch.GrammarRequest, "lexical_relations" => batch.RelationsRequest,
            "pronunciation" => batch.PronunciationRequest,
            "coverage" => new DictionaryCoreCoverageRequest("gehen", "de", "de", "en", "de-verb-v1", batch.SenseRequest.ExistingData),
            _ => throw new ArgumentException(nameof(stage))
        };
        object result = stage switch
        {
            "sense_inventory" => batch.SenseResult, "translation_completion" => batch.TranslationResult,
            "grammar_morphology" => batch.GrammarResult, "lexical_relations" => batch.RelationsResult,
            "pronunciation" => batch.PronunciationResult,
            "coverage" => new DictionaryCoreCoverageResult(DictionaryCoreCoverageContract.SchemaVersion, "sense_inventory",
                "completed", new("assessed", ["sense_1"], [], ["translation_1"], []), [], null),
            _ => throw new ArgumentException(nameof(stage))
        };
        var wrapped = DictionaryAiIdentityStageRequest.Create(request, Simple);
        return (wrapped, Version(result, wrapped.SchemaVersion));
    }

    internal static object Version(object result, string schema) => result switch
    {
        DictionaryAiSenseInventoryResult value => value with { SchemaVersion = schema },
        DictionaryAiTranslationCompletionResult value => value with { SchemaVersion = schema },
        DictionaryAiGrammarResult value => value with { SchemaVersion = schema },
        DictionaryAiLexicalRelationsResult value => value with { SchemaVersion = schema },
        DictionaryAiPronunciationResult value => value with { SchemaVersion = schema },
        DictionaryCoreCoverageResult value => value with { SchemaVersion = schema },
        _ => throw new ArgumentException(nameof(result))
    };

    internal static DictionaryAiIdentityStageBatch IdentityBatch()
    {
        var senses = Stage("sense_inventory"); var translations = Stage("translation_completion");
        var grammar = Stage("grammar_morphology"); var relations = Stage("lexical_relations");
        var pronunciation = Stage("pronunciation");
        return new(null, null, null, senses.Request, (DictionaryAiSenseInventoryResult)senses.Result,
            translations.Request, (DictionaryAiTranslationCompletionResult)translations.Result,
            grammar.Request, (DictionaryAiGrammarResult)grammar.Result,
            relations.Request, (DictionaryAiLexicalRelationsResult)relations.Result,
            pronunciation.Request, (DictionaryAiPronunciationResult)pronunciation.Result);
    }
}

