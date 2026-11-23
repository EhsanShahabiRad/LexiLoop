using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using static LexiLoop.Infrastructure.Tests.DictionaryAiComponentTestData;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiGrammarContractTests
{
    [Fact]
    public async Task Fake_provider_preserves_existing_data_and_returns_only_stage_owned_additions()
    {
        var request = GrammarRequest();
        var before = Serialize(request);
        IDictionaryAiGrammarProvider provider = new FakeGrammarProvider(Serialize(GrammarResult()));

        var result = await provider.EnrichAsync(request);

        Assert.Single(result.Data!.AtomicForms);
        Assert.Contains(result.Data.Additions.ActiveParadigms, slot => slot.Forms.Contains("bin gegangen"));
        Assert.Equal(before, Serialize(request));
    }

    [Fact]
    public void Unknown_and_not_applicable_are_explicit_and_do_not_claim_canonical_completeness()
    {
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            Classification = [new("separability", "unknown", [], null)],
            PrincipalParts = [new("past_participle", "not_applicable", [], "defective usage")],
            ActiveParadigms = [new("imperative", "present", "second", "singular",
                "not_applicable", [], "impersonal usage")],
            SenseValency = [new("sense_1", "unknown", null, [], [], null)]
        } } };

        GrammarContract().ValidateResult(GrammarRequest(), result);

        Assert.Equal("unknown", result.Data.Additions.Classification[0].AssessmentStatus);
    }

    [Fact]
    public void Sense_specific_auxiliaries_cases_and_complements_remain_separate()
    {
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            SenseValency = [
                new("sense_1", "known", "intransitive", ["sein"], [], null),
                new("sense_2", "known", "transitive", ["haben"], [
                    new("object", "required", "dative", null, null),
                    new("prepositional_object", "required", "accusative", "auf", null),
                    new("reflexive_pronoun", "optional", "accusative", null, null),
                    new("infinitive", "unknown", null, null, "zu + Infinitiv")
                ], null)
            ]
        } } };

        GrammarContract().ValidateResult(GrammarRequest(), result);

        Assert.NotEqual(result.Data.Additions.SenseValency[0].Auxiliaries[0],
            result.Data.Additions.SenseValency[1].Auxiliaries[0]);
    }

    [Fact]
    public void Proposals_flag_existing_rows_without_authorizing_replacement()
    {
        var request = GrammarRequest();
        var before = Serialize(request);
        var result = GrammarResult() with
        {
            Data = GrammarResult().Data! with { AcceptedFormRefs = [], AcceptedGrammarProfileRefs = [] },
            CorrectionProposals = [
                new("form_1", "grammar_mismatch", null, null),
                new("profile_1", "uncertain_content", null, null)
            ]
        };

        GrammarContract().ValidateResult(request, result);

        Assert.Equal(before, Serialize(request));
        var replacement = result with { CorrectionProposals = [
            new("form_1", "grammar_mismatch", "geht", "de"),
            new("profile_1", "uncertain_content", null, null)
        ] };
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(request, replacement));
    }

    [Theory]
    [MemberData(nameof(InvalidGrammarRequests))]
    public void Invalid_requests_are_rejected(DictionaryAiGrammarRequest request) =>
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateRequest(request));

    public static IEnumerable<object[]> InvalidGrammarRequests()
    {
        var request = GrammarRequest();
        var context = request.ExistingData;
        foreach (var lexeme in InvalidLexemes())
        {
            yield return [request with { ExistingData = context with { Lexeme = lexeme } }];
        }

        yield return [null!];
        yield return [request with { ExistingData = null! }];
        yield return [request with { QueryLanguage = "fr" }];
        yield return [request with { ReferenceLanguage = "de" }];
        yield return [request with { LearningLanguage = "en", ReferenceLanguage = "de" }];
        yield return [request with { QueryText = " " }];
        yield return [request with { QueryText = "\ud800" }];
        yield return [request with { CompletenessProfileVersion = "" }];
        yield return [request with { ExistingData = context with { Forms = null! } }];
        yield return [request with { ExistingData = context with { Forms = [null!] } }];
        yield return [request with { ExistingData = context with { Forms = [
            context.Forms[0] with { Reference = "sense_1" }
        ] } }];
        yield return [request with { ExistingData = context with { Forms = [
            context.Forms[0], context.Forms[0]
        ] } }];
        yield return [request with { ExistingData = context with { GrammarProfiles = null! } }];
        yield return [request with { ExistingData = context with { GrammarProfiles = [null!] } }];
        yield return [request with { ExistingData = context with { GrammarProfiles = [
            context.GrammarProfiles[0] with { Reference = "form_1" }
        ] } }];
        yield return [request with { ExistingData = context with { GrammarProfiles = [
            context.GrammarProfiles[0] with { ProfileType = " " }
        ] } }];
        yield return [request with { ExistingData = context with { GrammarProfiles = [
            context.GrammarProfiles[0] with { Data = null! }
        ] } }];
    }

    [Theory]
    [MemberData(nameof(InvalidProfiles))]
    public void Invalid_grammar_values_and_scope_are_rejected(DictionaryAiGrammarProfile profile)
    {
        var result = GrammarResult();
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(
            GrammarRequest(), result with { Data = result.Data! with { Additions = profile } }));
    }

    public static IEnumerable<object[]> InvalidProfiles()
    {
        var profile = EmptyProfile();
        yield return [null!];
        yield return [profile with { Classification = null! }];
        yield return [profile with { PrincipalParts = null! }];
        yield return [profile with { ActiveParadigms = null! }];
        yield return [profile with { SenseValency = null! }];
        foreach (var feature in new DictionaryAiGrammarFeature[]
        {
            null!,
            new("passive", "known", ["yes"], null),
            new("reflexivity", "false", [], null),
            new("reflexivity", "known", [], null),
            new("reflexivity", "unknown", ["non_reflexive"], null),
            new("reflexivity", "not_applicable", [], null),
            new("reflexivity", "known", ["true"], null),
            new("reflexivity", "known", ["reflexive", "reflexive"], null),
            new("reflexivity", "known", null!, null),
            new("reflexivity", "unknown", [], ""),
            new("reflexivity", "known", ["reflexive"], "x\n")
        })
        {
            yield return [profile with { Classification = [feature] }];
        }

        yield return [profile with { Classification = [
            new("reflexivity", "unknown", [], null), new("reflexivity", "unknown", [], null)
        ] }];
        yield return [profile with { PrincipalParts = [new("present_participle", "known", ["gehend"], null)] }];
        yield return [profile with { PrincipalParts = [new("auxiliary", "known", ["werden"], null)] }];
        yield return [profile with { PrincipalParts = [new("infinitive", "known", ["gehen", "gehen"], null)] }];
        yield return [profile with { PrincipalParts = [
            new("infinitive", "known", ["gehen"], null), new("infinitive", "unknown", [], null)
        ] }];
        yield return [profile with { ActiveParadigms = [null!] }];
        yield return [profile with { ActiveParadigms = [
            new("indicative", "present", "first", "singular", "unknown", ["gehe"], null)
        ] }];
        yield return [profile with { ActiveParadigms = [
            new("indicative", "present", "first", "singular", "known", ["gehe"], null),
            new("indicative", "present", "first", "singular", "known", ["gehe"], null)
        ] }];
        foreach (var valency in new DictionaryAiSenseValency[]
        {
            null!,
            new("foreign", "known", "transitive", [], [], null),
            new("sense_1", "unknown", "transitive", [], [], null),
            new("sense_1", "not_applicable", null, [], [], null),
            new("sense_1", "known", null, [], [], null),
            new("sense_1", "known", "transitive", ["werden"], [], null),
            new("sense_1", "known", "transitive", ["haben", "haben"], [], null),
            new("sense_1", "known", "transitive", null!, [], null),
            new("sense_1", "known", "transitive", [], null!, null)
        })
        {
            yield return [profile with { SenseValency = [valency] }];
        }

        yield return [profile with { SenseValency = [
            new("sense_1", "unknown", null, [], [], null),
            new("sense_1", "unknown", null, [], [], null)
        ] }];
        foreach (var complement in new DictionaryAiComplement[]
        {
            null!,
            new("object", "required", "nominative", null, null),
            new("object", "required", "dative", "mit", null),
            new("object", "maybe", "dative", null, null),
            new("prepositional_object", "required", "accusative", null, null),
            new("prepositional_object", "required", "accusative", "auf an", null),
            new("reflexive_pronoun", "required", "genitive", null, null),
            new("clause", "required", "dative", null, "dass + Satz"),
            new("infinitive", "required", null, null, null),
            new("predicative", "required", "dative", null, "als + Nomen"),
            new("unknown", "required", null, null, null)
        })
        {
            yield return [profile with { SenseValency = [
                new("sense_1", "known", "transitive", [], [complement], null)
            ] }];
        }
    }

    [Theory]
    [InlineData("indicative", "present", "first", "singular", true)]
    [InlineData("indicative", "preterite", "third", "plural", true)]
    [InlineData("indicative", "perfect", "second", "singular", true)]
    [InlineData("indicative", "pluperfect", "first", "plural", true)]
    [InlineData("indicative", "future_i", "third", "singular", true)]
    [InlineData("indicative", "future_ii", "second", "plural", true)]
    [InlineData("subjunctive_i", "present", "first", "singular", true)]
    [InlineData("subjunctive_i", "perfect", "first", "singular", true)]
    [InlineData("subjunctive_i", "future_i", "first", "singular", true)]
    [InlineData("subjunctive_i", "future_ii", "first", "singular", true)]
    [InlineData("subjunctive_i", "preterite", "first", "singular", false)]
    [InlineData("subjunctive_i", "pluperfect", "first", "singular", false)]
    [InlineData("subjunctive_ii", "preterite", "first", "singular", true)]
    [InlineData("subjunctive_ii", "pluperfect", "first", "singular", true)]
    [InlineData("subjunctive_ii", "wuerde_present", "first", "singular", true)]
    [InlineData("subjunctive_ii", "wuerde_perfect", "first", "singular", true)]
    [InlineData("subjunctive_ii", "present", "first", "singular", false)]
    [InlineData("imperative", "present", "second", "singular", true)]
    [InlineData("imperative", "present", "second", "plural", true)]
    [InlineData("imperative", "present", "formal", null, true)]
    [InlineData("imperative", "present", "first", "plural", true)]
    [InlineData("imperative", "present", "first", "singular", false)]
    [InlineData("imperative", "preterite", "second", "singular", false)]
    [InlineData("passive", "present", "third", "singular", false)]
    [InlineData("indicative", "present", "fourth", "singular", false)]
    [InlineData("indicative", "present", "first", null, false)]
    public void Only_approved_active_mood_tense_and_person_slots_are_allowed(
        string mood, string tense, string person, string? number, bool valid)
    {
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            ActiveParadigms = [new(mood, tense, person, number, "known", ["gehe"], null)]
        } } };
        if (valid)
        {
            GrammarContract().ValidateResult(GrammarRequest(), result);
        }
        else
        {
            Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(), result));
        }
    }

    [Theory]
    [InlineData("bin gegangen", "present")]
    [InlineData("geht", " ")]
    [InlineData(" geht", "present")]
    [InlineData("geht\n", "present")]
    [InlineData("", "present")]
    public void Atomic_forms_cannot_be_multiword_untrimmed_or_untyped(string text, string type)
    {
        var result = GrammarResult();
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(),
            result with { Data = result.Data! with { AtomicForms = [new(text, type, null, null, null, null)] } }));
    }

    [Fact]
    public void Existing_grammar_cannot_be_disguised_as_additions_even_when_flagged()
    {
        var request = GrammarRequest();
        var existing = GrammarResult().Data!.Additions;
        request = request with { ExistingData = request.ExistingData with
        {
            GrammarProfiles = [new("profile_1", "verb", existing)]
        } };
        var result = GrammarResult() with
        {
            Data = GrammarResult().Data! with { AcceptedGrammarProfileRefs = [] },
            CorrectionProposals = [new("profile_1", "grammar_mismatch", null, null)]
        };
        Assert.Equal("existing_grammar_conflict", Assert.Throws<DictionaryAiContractException>(
            () => GrammarContract().ValidateResult(request, result)).ReasonCode);
    }

    [Fact]
    public void Existing_and_new_atomic_form_duplicates_use_case_sensitive_Nfc_identity()
    {
        var request = GrammarRequest();
        var result = GrammarResult();
        request = request with { ExistingData = request.ExistingData with
        {
            Forms = [new("form_1", new("géh", "variant", null, null, null, null))]
        } };
        Assert.Equal("duplicate_form", Assert.Throws<DictionaryAiContractException>(() =>
            GrammarContract().ValidateResult(request, result with { Data = result.Data! with
            {
                AtomicForms = [new("ge\u0301h", "variant", null, null, null, null)]
            } })).ReasonCode);
        GrammarContract().ValidateResult(request, result with { Data = result.Data! with
        {
            AtomicForms = [new("Géh", "variant", null, null, null, null)]
        } });
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("duplicate")]
    [InlineData("cross_scope")]
    [InlineData("overlap")]
    public void Existing_forms_and_profiles_must_be_accounted_exactly_once(string kind)
    {
        var result = GrammarResult();
        result = kind switch
        {
            "missing" => result with { Data = result.Data! with { AcceptedFormRefs = [] } },
            "foreign" => result with { Data = result.Data! with { AcceptedFormRefs = ["foreign"] } },
            "duplicate" => result with { Data = result.Data! with { AcceptedFormRefs = ["form_1", "form_1"] } },
            "cross_scope" => result with { Data = result.Data! with { AcceptedFormRefs = ["profile_1"] } },
            _ => result with { CorrectionProposals = [new("form_1", "uncertain_content", null, null)] }
        };
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(), result));
    }

    [Theory]
    [InlineData("schemaVersion", "wrong")]
    [InlineData("stage", "lexical_relations")]
    [InlineData("status", "not_found")]
    [InlineData("reasonCode", "insufficient_confidence")]
    public void Wrong_envelope_is_rejected(string name, string value)
    {
        var root = JsonNode.Parse(Serialize(GrammarResult()))!;
        root[name] = value;
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ReadResponse(GrammarRequest(), root.ToJsonString()));
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("invalid_input", "invalid_stage_input")]
    [InlineData("refused", "provider_refusal")]
    public void Failure_envelopes_have_no_candidate_data_or_proposals(string status, string reason)
    {
        var result = GrammarResult() with { Status = status, ReasonCode = reason, Data = null };
        GrammarContract().ReadResponse(GrammarRequest(), Serialize(result));
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(
            GrammarRequest(), result with { Data = GrammarResult().Data }));
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(
            GrammarRequest(), result with { ReasonCode = "provider_message" }));
    }

    [Fact]
    public async Task Fake_provider_honors_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        IDictionaryAiGrammarProvider provider = new FakeGrammarProvider(Serialize(GrammarResult()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            provider.EnrichAsync(GrammarRequest(), cancellation.Token));
    }

    [Theory]
    [InlineData("classification")]
    [InlineData("principal_parts")]
    [InlineData("paradigm")]
    [InlineData("valency")]
    public void Each_existing_profile_region_is_add_only_even_when_the_profile_is_flagged(string region)
    {
        var additions = GrammarResult().Data!.Additions;
        var existing = region switch
        {
            "classification" => EmptyProfile() with { Classification = additions.Classification },
            "principal_parts" => EmptyProfile() with { PrincipalParts = additions.PrincipalParts },
            "paradigm" => EmptyProfile() with { ActiveParadigms = additions.ActiveParadigms },
            _ => EmptyProfile() with { SenseValency = additions.SenseValency }
        };
        var request = GrammarRequest();
        request = request with { ExistingData = request.ExistingData with
        {
            GrammarProfiles = [new("profile_1", "verb", existing)]
        } };
        var result = GrammarResult();
        result = result with
        {
            Data = result.Data! with { AcceptedGrammarProfileRefs = [] },
            CorrectionProposals = [new("profile_1", "grammar_mismatch", null, null)]
        };
        Assert.Equal("existing_grammar_conflict", Assert.Throws<DictionaryAiContractException>(
            () => GrammarContract().ValidateResult(request, result)).ReasonCode);
    }

    [Theory]
    [InlineData("separability", "separable", "non_separable")]
    [InlineData("reflexivity", "reflexive", "non_reflexive")]
    [InlineData("conjugation_class", "weak", "strong")]
    public void Contradictory_scalar_classification_values_are_not_accepted(
        string key, string first, string second)
    {
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            Classification = [new(key, "known", [first, second], null)]
        } } };
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(), result));
    }

    [Fact]
    public void Form_slot_metadata_must_be_coherent_and_duplicate_complements_are_rejected()
    {
        var result = GrammarResult();
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(),
            result with { Data = result.Data! with { AtomicForms = [
                new("ging", "preterite", "indicative", null, null, null)
            ] } }));
        var complement = new DictionaryAiComplement("object", "required", "dative", null, null);
        Assert.Throws<DictionaryAiContractException>(() => GrammarContract().ValidateResult(GrammarRequest(),
            result with { Data = result.Data! with { Additions = EmptyProfile() with
            {
                SenseValency = [new("sense_1", "known", "transitive", [], [complement, complement], null)]
            } } }));
    }

    [Fact]
    public void Known_auxiliary_and_unknown_requirement_are_not_coerced_to_booleans()
    {
        var result = GrammarResult();
        result = result with { Data = result.Data! with { Additions = EmptyProfile() with
        {
            Classification = [
                new("auxiliary_selection", "known", ["haben", "sein"], null),
                new("verb_kind", "known", ["impersonal", "defective"], null)
            ],
            PrincipalParts = [new("auxiliary", "known", ["haben", "sein"], null)]
        } } };
        GrammarContract().ValidateResult(GrammarRequest(), result);
        Assert.Equal(2, result.Data.Additions.PrincipalParts[0].Values.Count);
    }

    private sealed class FakeGrammarProvider(string responseJson) : IDictionaryAiGrammarProvider
    {
        public Task<DictionaryAiGrammarResult> EnrichAsync(
            DictionaryAiGrammarRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(GrammarContract().ReadResponse(request, responseJson));
        }
    }
}

internal static class DictionaryAiComponentTestData
{
    internal static DictionaryAiComponentLimits Limits() => new(160, 3, 4, 3, 100, 4, 6, 3, 30000);

    internal static DictionaryAiGrammarContract GrammarContract(DictionaryAiComponentLimits? limits = null) =>
        new(limits ?? Limits(), ["de", "en"], ["verb", "noun"]);

    internal static DictionaryAiLexicalRelationsContract RelationsContract(DictionaryAiComponentLimits? limits = null) =>
        new(limits ?? Limits(), ["de", "en"], ["verb", "noun"]);

    internal static DictionaryAiComponentContext Lexeme() => new("lexeme_1", "gehen", "verb", "word", [
        new("sense_1", "sich zu Fuss bewegen", "de", null, null, null),
        new("sense_2", "einen Ort verlassen", "de", null, null, null)
    ]);

    internal static IEnumerable<DictionaryAiComponentContext> InvalidLexemes()
    {
        var context = Lexeme();
        yield return null!;
        yield return context with { LexemeRef = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" };
        yield return context with { Lemma = " " };
        yield return context with { PartOfSpeechCode = "unknown" };
        yield return context with { EntryKind = "sentence" };
        yield return context with { Senses = [] };
        yield return context with { Senses = null! };
        yield return context with { Senses = [null!] };
        yield return context with { Senses = [context.Senses[0], context.Senses[0]] };
        yield return context with { Senses = [context.Senses[0] with { Reference = "lexeme_1" }] };
        yield return context with { Senses = [context.Senses[0] with { DefinitionLanguage = "fr" }] };
        yield return context with { Senses = [context.Senses[0] with { UsageNote = "" }] };
    }

    internal static DictionaryAiGrammarProfile EmptyProfile() => new([], [], [], []);

    internal static DictionaryAiGrammarRequest GrammarRequest() => new(
        "gehen", "de", "de", "en", "de-verb-v1",
        new(Lexeme(), [new("form_1", new("geht", "present", null, null, null, null))],
            [new("profile_1", "verb", EmptyProfile())]));

    internal static DictionaryAiGrammarResult GrammarResult() => new(
        DictionaryAiGrammarContract.SchemaVersion, "grammar_morphology", "completed",
        new(["form_1"], ["profile_1"], [new("ging", "preterite", null, null, null, null)],
            new(
                [new("conjugation_class", "known", ["strong"], null)],
                [new("infinitive", "known", ["gehen"], null)],
                [new("indicative", "perfect", "first", "singular", "known", ["bin gegangen"], null)],
                [new("sense_1", "known", "intransitive", ["sein"], [], null)])),
        [], null);

    internal static DictionaryAiLexicalRelationsRequest RelationsRequest() => new(
        "gehen", "de", "de", "en", "de-verb-v1",
        new(Lexeme(), [new("relation_1", "sense_1", "synonym", new("laufen", "de", null, null))]));

    internal static DictionaryAiLexicalRelationsResult RelationsResult() => new(
        DictionaryAiLexicalRelationsContract.SchemaVersion, "lexical_relations", "completed",
        new([
            new("sense_1", "synonym", "assessed", ["relation_1"], [new("schreiten", "de", null, null)]),
            new("sense_1", "antonym", "assessed", [], []),
            new("sense_2", "synonym", "assessed", [], []),
            new("sense_2", "antonym", "assessed", [], [])
        ]), [], null);

    internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
