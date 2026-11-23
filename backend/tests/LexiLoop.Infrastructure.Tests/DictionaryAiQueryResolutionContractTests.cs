using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiQueryResolutionContractTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("headword", "de", "gehen")]
    [InlineData("inflected_form", "de", "ging")]
    [InlineData("reference_translation", "en", "going")]
    public async Task Fake_provider_returns_validated_candidates_without_external_access(
        string matchType,
        string queryLanguage,
        string queryText)
    {
        var contract = CreateContract();
        var request = CreateRequest() with { QueryLanguage = queryLanguage, QueryText = queryText };
        var candidate = CreateCandidate() with { MatchType = matchType, MatchedText = queryText };
        var expected = CreateResult() with { Data = new("word", [candidate]) };
        IDictionaryAiQueryResolutionProvider provider = new FakeProvider(contract, Serialize(expected));

        var actual = await provider.ResolveAsync(request);

        Assert.Equal("completed", actual.Status);
        Assert.Equal("gehen", Assert.Single(actual.Data!.Candidates).Lemma);
        Assert.Equal(queryLanguage, request.QueryLanguage);
        Assert.Equal("de", request.LearningLanguage);
        Assert.Equal("en", request.ReferenceLanguage);
    }

    [Fact]
    public void Request_contains_version_stage_and_opaque_context_not_database_identity()
    {
        var request = CreateRequest() with
        {
            ExistingData = [new("lexeme_1", "gehen", "verb", "word")]
        };
        CreateContract().ValidateRequest(request);

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(request, JsonOptions));

        Assert.Equal(DictionaryAiQueryResolutionContract.SchemaVersion,
            document.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("query_resolution", document.RootElement.GetProperty("stage").GetString());
        var context = document.RootElement.GetProperty("existingData")[0];
        Assert.Equal("lexeme_1", context.GetProperty("reference").GetString());
        Assert.False(context.TryGetProperty("id", out _));
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Invalid_requests_are_rejected(DictionaryAiQueryResolutionRequest request)
    {
        var exception = Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ValidateRequest(request));

        Assert.Equal("invalid_request", exception.ReasonCode);
    }

    public static IEnumerable<object[]> InvalidRequests()
    {
        var request = CreateRequest();
        yield return [null!];
        yield return [request with { QueryText = null! }];
        yield return [request with { QueryText = "" }];
        yield return [request with { QueryText = " ging " }];
        yield return [request with { QueryText = "ging\n" }];
        yield return [request with { QueryText = "\ud800" }];
        yield return [request with { QueryText = new string('a', 257) }];
        yield return [request with { LearningLanguage = "fr" }];
        yield return [request with { ReferenceLanguage = "de" }];
        yield return [request with { QueryLanguage = "fr" }];
        yield return [request with { CompletenessProfileVersion = "" }];
        yield return [request with { CompletenessProfileVersion = "profile with spaces" }];
        yield return [request with { ExistingData = null! }];
        yield return [request with { ExistingData = [null!] }];
        yield return [request with { ExistingData = [new("lexeme_1", "gehen", "unknown", "word")] }];
        yield return [request with { ExistingData = [new("lexeme_1", "gehen", "verb", "unknown")] }];
        yield return [request with { ExistingData = [new("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "gehen", "verb", "word")] }];
        yield return [request with
        {
            ExistingData =
            [
                new("lexeme_1", "gehen", "verb", "word"),
                new("lexeme_1", "laufen", "verb", "word")
            ]
        }];
    }

    [Theory]
    [InlineData("not_found", "no_lexical_candidate", "word")]
    [InlineData("invalid_input", "invalid_lexical_input", "sentence_or_free_text")]
    [InlineData("invalid_input", "invalid_lexical_input", "invalid")]
    [InlineData("uncertain", "insufficient_confidence", "word")]
    [InlineData("refused", "provider_refusal", "word")]
    public void Explicit_unsuccessful_results_have_no_candidates(
        string status,
        string reasonCode,
        string inputKind)
    {
        var result = CreateResult() with
        {
            Status = status,
            ReasonCode = reasonCode,
            Data = new(inputKind, [])
        };

        var actual = CreateContract().ReadResponse(CreateRequest(), Serialize(result));

        Assert.Equal(status, actual.Status);
        Assert.Empty(actual.Data!.Candidates);
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("refused", "provider_refusal")]
    public void Uncertainty_or_refusal_may_omit_data_but_not_the_reason(
        string status,
        string reasonCode)
    {
        var result = CreateResult() with { Status = status, ReasonCode = reasonCode, Data = null };

        Assert.Null(CreateContract().ReadResponse(CreateRequest(), Serialize(result)).Data);
    }

    [Theory]
    [MemberData(nameof(InvalidResults))]
    public void Invalid_results_are_rejected(DictionaryAiQueryResolutionResult result)
    {
        Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ValidateResult(CreateRequest(), result));
    }

    public static IEnumerable<object[]> InvalidResults()
    {
        var result = CreateResult();
        yield return [null!];
        yield return [result with { SchemaVersion = "legacy-v1" }];
        yield return [result with { Stage = "examples" }];
        yield return [result with { Status = "resolved" }];
        yield return [result with { Status = null! }];
        yield return [result with { Data = null }];
        yield return [result with { Data = new("word", []) }];
        yield return [result with { Data = new("word", null!) }];
        yield return [result with { Data = new("word", [null!]) }];
        yield return [result with { Data = new("sentence_or_free_text", [CreateCandidate()]) }];
        yield return [result with { Data = new("unsupported", [CreateCandidate()]) }];
        yield return [result with { ReasonCode = "private_provider_detail" }];
        yield return [result with { CorrectionProposals = null! }];
        yield return [result with { CorrectionProposals = [JsonSerializer.SerializeToElement(new { delete = true })] }];
        yield return [result with { Data = new("word", [CreateCandidate() with { PartOfSpeechCode = "unsupported" }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { EntryKind = "sentence" }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { MatchType = "reference_translation" }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { MatchedText = "changed_query" }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { Lemma = " " }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { Lemma = new string('a', 257) }]) }];
        yield return [result with { Data = new("word", [CreateCandidate() with { Lemma = "\ud800" }]) }];
        yield return [result with { Status = "not_found", ReasonCode = "no_lexical_candidate", Data = null }];
        yield return [result with { Status = "not_found", ReasonCode = "no_lexical_candidate", Data = new("invalid", []) }];
        yield return [result with { Status = "invalid_input", ReasonCode = "invalid_lexical_input", Data = new("word", []) }];
        yield return [result with { Status = "uncertain", ReasonCode = "private_provider_detail", Data = null }];
        yield return [result with { Status = "refused", ReasonCode = "provider_refusal" }];
    }

    [Theory]
    [InlineData("root", "wordId")]
    [InlineData("root", "provider")]
    [InlineData("data", "senses")]
    [InlineData("candidate", "id")]
    [InlineData("candidate", "normalizedText")]
    [InlineData("candidate", "sourceId")]
    [InlineData("candidate", "coverageStatus")]
    public void Unknown_or_backend_owned_json_fields_are_rejected(string location, string field)
    {
        var document = JsonNode.Parse(Serialize(CreateResult()))!;
        var target = location switch
        {
            "root" => document,
            "data" => document["data"]!,
            _ => document["data"]!["candidates"]![0]!
        };
        target[field] = "untrusted";

        var exception = Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ReadResponse(CreateRequest(), document.ToJsonString()));

        Assert.Equal("invalid_json", exception.ReasonCode);
        Assert.DoesNotContain("untrusted", exception.ToString());
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("root", "schemaVersion")]
    [InlineData("root", "stage")]
    [InlineData("root", "status")]
    [InlineData("root", "data")]
    [InlineData("root", "correctionProposals")]
    [InlineData("root", "reasonCode")]
    [InlineData("data", "inputKind")]
    [InlineData("data", "candidates")]
    [InlineData("candidate", "lemma")]
    [InlineData("candidate", "partOfSpeechCode")]
    [InlineData("candidate", "entryKind")]
    [InlineData("candidate", "matchType")]
    [InlineData("candidate", "matchedText")]
    public void Missing_json_members_are_rejected(string location, string field)
    {
        var document = JsonNode.Parse(Serialize(CreateResult()))!;
        var target = location switch
        {
            "root" => document,
            "data" => document["data"]!,
            _ => document["data"]!["candidates"]![0]!
        };
        target.AsObject().Remove(field);

        Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ReadResponse(CreateRequest(), document.ToJsonString()));
    }

    [Theory]
    [InlineData("status", "completed")]
    [InlineData("lemma", "gehen")]
    public void Duplicate_json_properties_are_rejected(string property, string value)
    {
        var original = $"\"{property}\":\"{value}\"";
        var response = Serialize(CreateResult()).Replace(original, $"{original},{original}");

        var exception = Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ReadResponse(CreateRequest(), response));

        Assert.Equal("duplicate_property", exception.ReasonCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Malformed_or_non_object_json_is_rejected(string response)
    {
        Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ReadResponse(CreateRequest(), response));
    }

    [Fact]
    public void Candidate_limits_reject_excess_without_silently_truncating_ambiguity()
    {
        var result = CreateResult() with
        {
            Data = new("word",
            [
                CreateCandidate(),
                CreateCandidate() with { Lemma = "laufen" },
                CreateCandidate() with { Lemma = "fahren" }
            ])
        };
        var contract = CreateContract(new(256, 256, 2, 16_384));

        Assert.Throws<DictionaryAiContractException>(() => contract.ValidateResult(CreateRequest(), result));
        Assert.Equal(3, result.Data.Candidates.Count);
    }

    [Fact]
    public void Identity_preserves_case_and_sharp_s_distinctions()
    {
        var result = CreateResult() with
        {
            Data = new("word",
            [
                CreateCandidate() with { Lemma = "Masse", PartOfSpeechCode = "noun" },
                CreateCandidate() with { Lemma = "Maße", PartOfSpeechCode = "noun" },
                CreateCandidate() with { Lemma = "Gehen", PartOfSpeechCode = "noun" },
                CreateCandidate()
            ])
        };

        var actual = CreateContract().ReadResponse(CreateRequest(), Serialize(result));

        Assert.Equal(4, actual.Data!.Candidates.Count);
    }

    [Theory]
    [InlineData("gehen", "gehen")]
    [InlineData("café", "cafe\u0301")]
    public void Exact_or_unicode_equivalent_candidate_duplicates_are_rejected(
        string firstLemma,
        string secondLemma)
    {
        var result = CreateResult() with
        {
            Data = new("word",
            [
                CreateCandidate() with { Lemma = firstLemma },
                CreateCandidate() with { Lemma = secondLemma }
            ])
        };

        var exception = Assert.Throws<DictionaryAiContractException>(
            () => CreateContract().ValidateResult(CreateRequest(), result));

        Assert.Equal("duplicate_candidate", exception.ReasonCode);
    }

    [Fact]
    public void Response_size_is_bounded_before_parsing()
    {
        var contract = CreateContract(new(256, 256, 5, 10));

        Assert.Equal("response_limit", Assert.Throws<DictionaryAiContractException>(
            () => contract.ReadResponse(CreateRequest(), Serialize(CreateResult()))).ReasonCode);
    }

    [Fact]
    public void Configuration_requires_explicit_positive_limits_and_reference_codes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateContract(new(0, 256, 5, 16_384)));
        Assert.Throws<ArgumentException>(() => new DictionaryAiQueryResolutionContract(
            new(256, 256, 5, 16_384), ["de"], ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiQueryResolutionContract(
            new(256, 256, 5, 16_384), ["de", "en"], []));
    }

    private static DictionaryAiQueryResolutionContract CreateContract(
        DictionaryAiQueryResolutionLimits? limits = null)
    {
        return new(limits ?? new(256, 256, 5, 16_384), ["de", "en"], ["verb", "noun"]);
    }

    private static DictionaryAiQueryResolutionRequest CreateRequest()
    {
        return new("ging", "de", "de", "en", "test-profile-v1", []);
    }

    private static DictionaryAiQueryResolutionCandidate CreateCandidate()
    {
        return new("gehen", "verb", "word", "inflected_form", "ging");
    }

    private static DictionaryAiQueryResolutionResult CreateResult()
    {
        return new(DictionaryAiQueryResolutionContract.SchemaVersion,
            DictionaryAiQueryResolutionContract.Stage, "completed",
            new("word", [CreateCandidate()]), [], null);
    }

    private static string Serialize(DictionaryAiQueryResolutionResult result)
    {
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    private sealed class FakeProvider(
        DictionaryAiQueryResolutionContract contract,
        string responseJson) : IDictionaryAiQueryResolutionProvider
    {
        public Task<DictionaryAiQueryResolutionResult> ResolveAsync(
            DictionaryAiQueryResolutionRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(contract.ReadResponse(request, responseJson));
        }
    }
}
