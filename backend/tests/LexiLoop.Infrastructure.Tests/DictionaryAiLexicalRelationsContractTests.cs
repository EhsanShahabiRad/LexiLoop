using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.DictionaryAiComponentTestData;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiLexicalRelationsContractTests
{
    [Fact]
    public async Task Fake_provider_assesses_both_relation_types_for_every_sense_in_the_learning_language()
    {
        var request = RelationsRequest() with { QueryText = "going", QueryLanguage = "en" };
        var before = Serialize(request);
        IDictionaryAiLexicalRelationsProvider provider = new FakeRelationsProvider(Serialize(RelationsResult()));

        var result = await provider.EnrichAsync(request);

        Assert.Equal(4, result.Data!.Assessments.Count);
        Assert.Equal("de", Assert.Single(result.Data.Assessments[0].Additions).TargetLanguage);
        Assert.Equal(before, Serialize(request));
    }

    [Fact]
    public void Explicit_successful_empty_is_different_from_uncertain_and_neither_creates_fake_rows()
    {
        var result = RelationsResult();
        var assessments = result.Data!.Assessments.ToArray();
        assessments[1] = assessments[1] with { AssessmentStatus = "uncertain" };
        result = result with { Data = new(assessments) };

        RelationsContract().ValidateResult(RelationsRequest(), result);

        Assert.Empty(result.Data.Assessments[1].Additions);
        Assert.Equal("uncertain", result.Data.Assessments[1].AssessmentStatus);
        Assert.Equal("assessed", result.Data.Assessments[2].AssessmentStatus);
        Assert.Empty(result.Data.Assessments[2].Additions);
    }

    [Fact]
    public void Empty_assessment_does_not_delete_existing_relation_and_requires_accounting()
    {
        var request = RelationsRequest();
        var before = Serialize(request);
        var result = RelationsResult();
        var assessments = result.Data!.Assessments.ToArray();
        assessments[0] = assessments[0] with
        {
            AssessmentStatus = "uncertain", AcceptedRelationRefs = [], Additions = []
        };
        result = result with { Data = new(assessments) };
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(request, result));

        result = result with { CorrectionProposals = [new("relation_1", "uncertain_content", null, null)] };
        RelationsContract().ValidateResult(request, result);

        Assert.Equal(before, Serialize(request));
        Assert.Single(request.ExistingData.Relations);
    }

    [Fact]
    public void Proposed_text_is_review_only_and_must_use_learning_language()
    {
        var result = RelationsResult();
        var assessments = result.Data!.Assessments.ToArray();
        assessments[0] = assessments[0] with { AcceptedRelationRefs = [] };
        result = result with
        {
            Data = new(assessments),
            CorrectionProposals = [new("relation_1", "relation_mismatch", "spazieren", "de")]
        };
        RelationsContract().ValidateResult(RelationsRequest(), result);
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(
            RelationsRequest(), result with
            {
                CorrectionProposals = [new("relation_1", "relation_mismatch", "walk", "en")]
            }));
    }

    [Theory]
    [MemberData(nameof(InvalidRelationRequests))]
    public void Invalid_request_scope_and_languages_are_rejected(DictionaryAiLexicalRelationsRequest request) =>
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateRequest(request));

    public static IEnumerable<object[]> InvalidRelationRequests()
    {
        var request = RelationsRequest();
        var context = request.ExistingData;
        foreach (var lexeme in InvalidLexemes())
        {
            yield return [request with { ExistingData = context with { Lexeme = lexeme } }];
        }

        yield return [null!];
        yield return [request with { ExistingData = null! }];
        yield return [request with { QueryText = "" }];
        yield return [request with { QueryLanguage = "fr" }];
        yield return [request with { ReferenceLanguage = "de" }];
        yield return [request with { LearningLanguage = "fr" }];
        yield return [request with { CompletenessProfileVersion = " " }];
        yield return [request with { ExistingData = context with { Relations = null! } }];
        yield return [request with { ExistingData = context with { Relations = [null!] } }];
        var relation = context.Relations[0];
        foreach (var invalid in new DictionaryAiExistingRelation[]
        {
            relation with { Reference = "sense_1" },
            relation with { Reference = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" },
            relation with { SenseRef = "foreign" },
            relation with { RelationType = "hypernym" },
            relation with { Target = null! },
            relation with { Target = relation.Target with { TargetLanguage = "en" } },
            relation with { Target = relation.Target with { TargetText = " " } }
        })
        {
            yield return [request with { ExistingData = context with { Relations = [invalid] } }];
        }

        yield return [request with { ExistingData = context with { Relations = [relation, relation] } }];
    }

    [Theory]
    [MemberData(nameof(InvalidAssessments))]
    public void Assessments_cannot_omit_scopes_mix_senses_or_fabricate_uncertain_relations(
        IReadOnlyList<DictionaryAiRelationAssessment> assessments)
    {
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(
            RelationsRequest(), RelationsResult() with { Data = new(assessments) }));
    }

    public static IEnumerable<object[]> InvalidAssessments()
    {
        var assessments = RelationsResult().Data!.Assessments;
        yield return [null!];
        yield return [Array.Empty<DictionaryAiRelationAssessment>()];
        yield return [assessments.Take(3).ToArray()];
        yield return [new[] { assessments[0], assessments[0], assessments[2], assessments[3] }];
        foreach (var invalid in new DictionaryAiRelationAssessment[]
        {
            null!,
            assessments[0] with { SenseRef = "foreign" },
            assessments[0] with { RelationType = "related_term" },
            assessments[0] with { AssessmentStatus = "complete" },
            assessments[0] with { AssessmentStatus = "uncertain" },
            assessments[0] with { AcceptedRelationRefs = null! },
            assessments[0] with { Additions = null! },
            assessments[0] with { AcceptedRelationRefs = ["foreign"] },
            assessments[0] with { AcceptedRelationRefs = ["relation_1", "relation_1"] },
            assessments[0] with { Additions = [null!] },
            assessments[0] with { Additions = [new("walk", "en", null, null)] },
            assessments[0] with { Additions = [new(" laufen", "de", null, null)] },
            assessments[0] with { Additions = [new("schreiten", "de", "", null)] },
            assessments[0] with { Additions = [new("schreiten", "de", null, "x\n")] },
            assessments[0] with { Additions = [
                new("schreiten", "de", null, null), new("schreiten", "de", "other note", null)
            ] },
            assessments[0] with { Additions = [new("laufen", "de", null, null)] }
        })
        {
            yield return [new[] { invalid, assessments[1], assessments[2], assessments[3] }];
        }

        yield return [new[] { assessments[0] with { AcceptedRelationRefs = [] },
            assessments[1] with { AcceptedRelationRefs = ["relation_1"] }, assessments[2], assessments[3] }];
        yield return [new[] { assessments[0] with { AcceptedRelationRefs = [] },
            assessments[1], assessments[2] with { AcceptedRelationRefs = ["relation_1"] }, assessments[3] }];
    }

    [Fact]
    public void Same_target_is_allowed_in_different_senses_but_Nfc_duplicates_in_one_scope_are_rejected()
    {
        var result = RelationsResult();
        var assessments = result.Data!.Assessments.ToArray();
        assessments[0] = assessments[0] with { Additions = [new("flanieren", "de", null, null)] };
        assessments[2] = assessments[2] with { Additions = [new("flanieren", "de", null, null)] };
        RelationsContract().ValidateResult(RelationsRequest(), result with { Data = new(assessments) });

        assessments[0] = assessments[0] with { Additions = [
            new("spazíeren", "de", null, null), new("spazi\u0301eren", "de", null, null)
        ] };
        Assert.Equal("duplicate_relation", Assert.Throws<DictionaryAiContractException>(() =>
            RelationsContract().ValidateResult(RelationsRequest(), result with { Data = new(assessments) })).ReasonCode);
    }

    [Theory]
    [InlineData("foreign", "relation_mismatch", null, null)]
    [InlineData("sense_1", "relation_mismatch", null, null)]
    [InlineData("relation_1", "meaning_mismatch", null, null)]
    [InlineData("relation_1", "relation_mismatch", "spazieren", null)]
    [InlineData("relation_1", "relation_mismatch", null, "de")]
    [InlineData("relation_1", "relation_mismatch", "", "de")]
    public void Foreign_wrong_stage_and_partial_proposals_are_rejected(
        string target, string reason, string? text, string? language)
    {
        var result = RelationsResult();
        var assessments = result.Data!.Assessments.ToArray();
        assessments[0] = assessments[0] with { AcceptedRelationRefs = [] };
        result = result with
        {
            Data = new(assessments),
            CorrectionProposals = [new(target, reason, text, language)]
        };
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(RelationsRequest(), result));
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("invalid_input", "invalid_stage_input")]
    [InlineData("refused", "provider_refusal")]
    public void Failure_envelopes_are_explicit_and_cannot_carry_data(string status, string reason)
    {
        var result = RelationsResult() with { Status = status, ReasonCode = reason, Data = null };
        RelationsContract().ReadResponse(RelationsRequest(), Serialize(result));
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(
            RelationsRequest(), result with { Data = RelationsResult().Data }));
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract().ValidateResult(
            RelationsRequest(), result with { CorrectionProposals = [new("relation_1", "uncertain_content", null, null)] }));
    }

    [Theory]
    [InlineData("schemaVersion", "wrong")]
    [InlineData("stage", "grammar_morphology")]
    [InlineData("status", "not_found")]
    [InlineData("reasonCode", "provider_refusal")]
    public void Invalid_response_envelopes_are_rejected(string name, string value)
    {
        var root = JsonNode.Parse(Serialize(RelationsResult()))!;
        root[name] = value;
        Assert.Throws<DictionaryAiContractException>(() =>
            RelationsContract().ReadResponse(RelationsRequest(), root.ToJsonString()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strict_json_rejects_unknown_backend_owned_fields_missing_members_duplicates_and_raw_prose(bool grammar)
    {
        var valid = grammar ? Serialize(GrammarResult()) : Serialize(RelationsResult());
        var root = JsonNode.Parse(valid)!;
        var invalid = new List<string> { "", "null", "[]", "not json", valid + " extra" };
        foreach (var name in new[] { "id", "sourceId", "coverageStatus", "reviewStatus", "normalizedText" })
        {
            var clone = root.DeepClone();
            clone[name] = "provider-owned";
            invalid.Add(clone.ToJsonString());
        }

        var missing = root.DeepClone().AsObject();
        missing.Remove("correctionProposals");
        invalid.Add(missing.ToJsonString());
        var wrongCase = root.DeepClone().AsObject();
        wrongCase["Status"] = wrongCase["status"]!.DeepClone();
        wrongCase.Remove("status");
        invalid.Add(wrongCase.ToJsonString());
        invalid.Add(valid.Replace("\"status\":\"completed\"", "\"status\":\"completed\",\"status\":\"completed\""));

        var nested = root.DeepClone();
        if (grammar)
        {
            nested["data"]!["additions"]!["classification"]![0]!["coverageStatus"] = "complete";
        }
        else
        {
            nested["data"]!["assessments"]![0]!["additions"]![0]!["targetWordId"] = "provider-owned";
        }
        invalid.Add(nested.ToJsonString());

        foreach (var json in invalid)
        {
            var exception = Assert.Throws<DictionaryAiContractException>(() => Read(grammar, json));
            Assert.Null(exception.InnerException);
            Assert.Equal("The dictionary AI contract was rejected.", exception.Message);
        }

        var duplicateNested = grammar
            ? valid.Replace("\"key\":\"conjugation_class\"", "\"key\":\"conjugation_class\",\"key\":\"reflexivity\"")
            : valid.Replace("\"targetText\":\"schreiten\"", "\"targetText\":\"schreiten\",\"targetText\":\"laufen\"");
        Assert.Equal("duplicate_property", Assert.Throws<DictionaryAiContractException>(
            () => Read(grammar, duplicateNested)).ReasonCode);
    }

    [Fact]
    public void All_resource_limits_are_caller_supplied_positive_and_enforced()
    {
        var limits = Limits();
        var invalid = new[]
        {
            limits with { MaxTextLength = 0 }, limits with { MaxSenses = 0 },
            limits with { MaxForms = 0 }, limits with { MaxProfiles = 0 },
            limits with { MaxParadigmSlots = 0 }, limits with { MaxAlternatives = 0 },
            limits with { MaxComplements = 0 }, limits with { MaxRelationsPerAssessment = 0 },
            limits with { MaxResponseLength = 0 }
        };
        foreach (var candidate in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => GrammarContract(candidate));
            Assert.Throws<ArgumentOutOfRangeException>(() => RelationsContract(candidate));
        }

        Assert.Throws<ArgumentNullException>(() => new DictionaryAiGrammarContract(null!, ["de", "en"], ["verb"]));
        Assert.Throws<ArgumentNullException>(() => new DictionaryAiLexicalRelationsContract(limits, null!, ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiGrammarContract(limits, ["de"], ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiLexicalRelationsContract(limits, ["de", "en"], [" "]));
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract(limits with { MaxTextLength = 2 })
            .ValidateRequest(GrammarRequest()));
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract(limits with { MaxSenses = 1 })
            .ValidateRequest(RelationsRequest()));
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract(limits with { MaxForms = 1 })
            .ValidateResult(GrammarRequest(), GrammarResult()));
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract(limits with { MaxRelationsPerAssessment = 1 })
            .ValidateResult(RelationsRequest(), RelationsResult()));
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract(limits with { MaxResponseLength = 10 })
            .ReadResponse(GrammarRequest(), Serialize(GrammarResult())));
        Assert.Throws<DictionaryAiContractException>(() => RelationsContract(limits with { MaxResponseLength = 10 })
            .ReadResponse(RelationsRequest(), Serialize(RelationsResult())));

        var request = GrammarRequest();
        request = request with { ExistingData = request.ExistingData with
        {
            GrammarProfiles = [
                request.ExistingData.GrammarProfiles[0],
                new("profile_2", "principal_parts", EmptyProfile())
            ]
        } };
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract(limits with { MaxProfiles = 1 }).ValidateRequest(request));
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            PrincipalParts = [new("preterite", "known", ["ging", "gieng"], null)]
        } } };
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract(limits with { MaxAlternatives = 1 })
            .ValidateResult(GrammarRequest(), result));
    }

    [Fact]
    public async Task Fake_provider_honors_cancellation_without_external_calls()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        IDictionaryAiLexicalRelationsProvider provider = new FakeRelationsProvider(Serialize(RelationsResult()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            provider.EnrichAsync(RelationsRequest(), cancellation.Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nested_required_members_types_nulls_and_depth_are_strict(bool grammar)
    {
        var root = JsonNode.Parse(grammar ? Serialize(GrammarResult()) : Serialize(RelationsResult()))!;
        var invalid = new List<string>();
        foreach (var name in new[] { "data", "correctionProposals" })
        {
            var clone = root.DeepClone();
            clone[name] = null;
            invalid.Add(clone.ToJsonString());
        }

        var missing = root.DeepClone();
        var wrongType = root.DeepClone();
        var nullElement = root.DeepClone();
        if (grammar)
        {
            missing["data"]!["additions"]!["classification"]![0]!.AsObject().Remove("note");
            wrongType["data"]!["additions"]!["classification"]![0]!["values"] = true;
            nullElement["data"]!["atomicForms"]![0] = null;
        }
        else
        {
            missing["data"]!["assessments"]![0]!.AsObject().Remove("assessmentStatus");
            wrongType["data"]!["assessments"]![0]!["additions"] = true;
            nullElement["data"]!["assessments"]![0] = null;
        }

        invalid.Add(missing.ToJsonString());
        invalid.Add(wrongType.ToJsonString());
        invalid.Add(nullElement.ToJsonString());
        invalid.Add(new string('[', 17) + "0" + new string(']', 17));
        foreach (var json in invalid)
        {
            Assert.Throws<DictionaryAiContractException>(() => Read(grammar, json));
        }
    }

    [Fact]
    public void Aggregate_paradigm_complement_and_existing_relation_limits_are_enforced()
    {
        var request = GrammarRequest();
        var slot = GrammarResult().Data!.Additions.ActiveParadigms[0];
        request = request with { ExistingData = request.ExistingData with
        {
            GrammarProfiles = [new("profile_1", "verb", EmptyProfile() with { ActiveParadigms = [slot] })]
        } };
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            ActiveParadigms = [slot with { Person = "second" }]
        } } };
        Assert.Equal("grammar_limit", Assert.Throws<DictionaryAiContractException>(() =>
            GrammarContract(Limits() with { MaxParadigmSlots = 1 }).ValidateResult(request, result)).ReasonCode);

        var complement = new DictionaryAiComplement("object", "required", "dative", null, null);
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            SenseValency = [new("sense_1", "known", "transitive", [],
                [complement, complement with { Case = "accusative" }], null)]
        } } };
        Assert.Throws<DictionaryAiContractException>(() =>
            GrammarContract(Limits() with { MaxComplements = 1 }).ValidateResult(GrammarRequest(), result));

        var relationRequest = RelationsRequest();
        var existing = relationRequest.ExistingData.Relations[0];
        relationRequest = relationRequest with { ExistingData = relationRequest.ExistingData with
        {
            Relations = [existing, existing with { Reference = "relation_2" }]
        } };
        Assert.Equal("relation_limit", Assert.Throws<DictionaryAiContractException>(() =>
            RelationsContract(Limits() with { MaxRelationsPerAssessment = 1 }).ValidateRequest(relationRequest)).ReasonCode);
    }

    [Fact]
    public void Duplicate_existing_relations_are_preserved_and_can_only_be_flagged_not_replaced()
    {
        var request = RelationsRequest();
        var existing = request.ExistingData.Relations[0];
        request = request with { ExistingData = request.ExistingData with
        {
            Relations = [existing, existing with { Reference = "relation_2" }]
        } };
        var result = RelationsResult() with
        {
            CorrectionProposals = [new("relation_2", "suspected_duplicate", null, null)]
        };
        RelationsContract().ValidateResult(request, result);
        Assert.Equal(2, request.ExistingData.Relations.Count);

        var assessments = result.Data!.Assessments.ToArray();
        assessments[0] = assessments[0] with { Additions = [existing.Target] };
        Assert.Equal("duplicate_relation", Assert.Throws<DictionaryAiContractException>(() =>
            RelationsContract().ValidateResult(request, result with { Data = new(assessments) })).ReasonCode);
    }

    private static void Read(bool grammar, string json)
    {
        if (grammar)
        {
            GrammarContract().ReadResponse(GrammarRequest(), json);
        }
        else
        {
            RelationsContract().ReadResponse(RelationsRequest(), json);
        }
    }

    private sealed class FakeRelationsProvider(string responseJson) : IDictionaryAiLexicalRelationsProvider
    {
        public Task<DictionaryAiLexicalRelationsResult> EnrichAsync(
            DictionaryAiLexicalRelationsRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(RelationsContract().ReadResponse(request, responseJson));
        }
    }
}
