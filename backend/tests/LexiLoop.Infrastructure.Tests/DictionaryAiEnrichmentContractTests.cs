using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiEnrichmentContractTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Fake_sense_provider_accounts_for_existing_senses_and_adds_learning_language_definitions()
    {
        var request = SenseRequest();
        var result = SenseResult() with { Data = new(["sense_1", "sense_2"], [NewSense()]) };
        var before = Serialize(request);
        IDictionaryAiSenseInventoryProvider provider = new FakeSenseProvider(Contract(), Serialize(result));

        var actual = await provider.ReviewAsync(request);

        Assert.Equal("de", Assert.Single(actual.Data!.NewSenses).DefinitionLanguage);
        Assert.Equal(2, actual.Data.AcceptedSenseRefs.Count);
        Assert.Equal(before, Serialize(request));
    }

    [Fact]
    public async Task Fake_translation_provider_completes_each_sense_without_recreating_source_data()
    {
        var request = TranslationRequest();
        var before = Serialize(request);
        IDictionaryAiTranslationCompletionProvider provider =
            new FakeTranslationProvider(Contract(), Serialize(TranslationResult()));

        var actual = await provider.CompleteAsync(request);

        var addition = Assert.Single(actual.Data!.NewTranslations);
        Assert.Equal("sense_2", addition.SenseRef);
        Assert.Equal("en", addition.TranslationLanguage);
        Assert.Null(addition.TargetLookup);
        Assert.Equal(before, Serialize(request));
    }

    [Fact]
    public void Canonical_context_with_unknown_legacy_definition_language_is_preserved()
    {
        var request = SenseRequest();
        var legacySense = request.ExistingData.Senses[0] with { DefinitionLanguage = null };
        request = request with
        {
            ExistingData = request.ExistingData with { Senses = [legacySense, request.ExistingData.Senses[1]] }
        };

        Contract().ValidateRequest(request);
        Contract().ValidateResult(request, SenseResult());

        Assert.Null(request.ExistingData.Senses[0].DefinitionLanguage);
    }

    [Fact]
    public void Sense_proposals_are_review_only_and_do_not_remove_or_overwrite_existing_context()
    {
        var request = SenseRequest();
        var before = Serialize(request);
        var result = SenseResult() with
        {
            Data = new(["sense_1"], []),
            CorrectionProposals = [new("sense_2", "meaning_mismatch", "einen Platz verlassen", "de")]
        };

        Contract().ValidateResult(request, result);

        Assert.Equal(before, Serialize(request));
        Assert.Equal(2, request.ExistingData.Senses.Count);
    }

    [Fact]
    public void Translation_proposals_do_not_delete_existing_rows_or_count_as_accepted_translations()
    {
        var result = TranslationResult() with
        {
            Data = new([], [
                NewTranslation() with { SenseRef = "sense_1", TranslationText = "go" },
                NewTranslation()
            ]),
            CorrectionProposals = [new("translation_1", "translation_mismatch", null, null)]
        };
        var request = TranslationRequest();
        var before = Serialize(request);

        Contract().ValidateResult(request, result);

        Assert.Equal(before, Serialize(request));
        Assert.Single(request.ExistingData.Senses[0].Translations);
        var incomplete = result with { Data = new([], [NewTranslation()]) };
        Assert.Equal("incomplete_translations", Assert.Throws<DictionaryAiContractException>(
            () => Contract().ValidateResult(request, incomplete)).ReasonCode);
    }

    [Theory]
    [MemberData(nameof(InvalidContexts))]
    public void Invalid_context_is_rejected_for_both_stages(DictionaryAiEnrichmentContext context)
    {
        Assert.Throws<DictionaryAiContractException>(
            () => Contract().ValidateRequest(SenseRequest() with { ExistingData = context }));
        Assert.Throws<DictionaryAiContractException>(
            () => Contract().ValidateRequest(TranslationRequest() with { ExistingData = context }));
    }

    public static IEnumerable<object[]> InvalidContexts()
    {
        var context = Context();
        var first = context.Senses[0];
        yield return [null!];
        yield return [context with { LexemeRef = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" }];
        yield return [context with { Lemma = " " }];
        yield return [context with { PartOfSpeechCode = "unknown" }];
        yield return [context with { EntryKind = "sentence" }];
        yield return [context with { Senses = null! }];
        yield return [context with { Senses = [null!] }];
        yield return [context with { Senses = [first, first] }];
        yield return [context with { Senses = [first with { Reference = context.LexemeRef }] }];
        yield return [context with { Senses = [first with { DefinitionLanguage = "fr" }] }];
        yield return [context with { Senses = [first with { Translations = null! }] }];
        yield return [context with { Senses = [first with { Translations = [null!] }] }];
        yield return [context with { Senses = [first with
        {
            Translations = [first.Translations[0] with { Reference = first.Reference }]
        }] }];
        yield return [context with { Senses = [first with
        {
            Translations = [first.Translations[0] with { TranslationLanguage = "de" }]
        }] }];
        yield return [context with { Senses = [first with
        {
            Translations = [first.Translations[0], first.Translations[0] with { Reference = "translation_2" }]
        }] }];
        yield return [context with { Senses = [first with
        {
            Translations = [
                first.Translations[0],
                first.Translations[0] with { Reference = "translation_2", TranslationText = "go" },
                first.Translations[0] with { Reference = "translation_3", TranslationText = "move" },
                first.Translations[0] with { Reference = "translation_4", TranslationText = "stroll" }
            ]
        }] }];
    }

    [Fact]
    public void Requests_require_valid_directed_languages_and_profile_without_fabricating_senses()
    {
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            SenseRequest() with { QueryLanguage = "fr" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            SenseRequest() with { ReferenceLanguage = "de" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            TranslationRequest() with { LearningLanguage = "fr" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            TranslationRequest() with { CompletenessProfileVersion = " " }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            SenseRequest() with { QueryText = "\ud800" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            (DictionaryAiSenseInventoryRequest)null!));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            (DictionaryAiTranslationCompletionRequest)null!));

        var empty = Context() with { Senses = [] };
        Contract().ValidateRequest(SenseRequest() with { ExistingData = empty });
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            TranslationRequest() with { ExistingData = empty }));
    }

    [Theory]
    [MemberData(nameof(InvalidResults))]
    public void Invalid_results_fail_closed(string stage, object? result)
    {
        if (stage == "sense")
        {
            Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
                SenseRequest(), (DictionaryAiSenseInventoryResult)result!));
        }
        else
        {
            Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
                TranslationRequest(), (DictionaryAiTranslationCompletionResult)result!));
        }
    }

    public static IEnumerable<object[]> InvalidResults()
    {
        var sense = SenseResult();
        yield return ["sense", null!];
        yield return ["sense", sense with { SchemaVersion = "legacy" }];
        yield return ["sense", sense with { Stage = "examples" }];
        yield return ["sense", sense with { Status = "resolved" }];
        yield return ["sense", sense with { Data = null }];
        yield return ["sense", sense with { ReasonCode = "untrusted_detail" }];
        yield return ["sense", sense with { CorrectionProposals = null! }];
        yield return ["sense", sense with { Data = new(null!, []) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], null!) }];
        yield return ["sense", sense with { Data = new(["sense_1"], []) }];
        yield return ["sense", sense with { Data = new(["sense_1", "unknown"], []) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_1"], []) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], [null!]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], [NewSense() with { DefinitionLanguage = "en" }]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], [NewSense() with { DefinitionText = " " }]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], [NewSense() with { UsageNote = new string('a', 257) }]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"],
            [NewSense() with { DefinitionText = Context().Senses[0].DefinitionText! }]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"], [NewSense(), NewSense()]) }];
        yield return ["sense", sense with { Data = new(["sense_1", "sense_2"],
            [NewSense(), NewSense(), NewSense(), NewSense()]) }];
        yield return ["sense", sense with { CorrectionProposals = [new("sense_1", "meaning_mismatch", null, null)] }];
        yield return ["sense", sense with { Data = new(["sense_1"], []),
            CorrectionProposals = [new("translation_1", "meaning_mismatch", null, null)] }];
        yield return ["sense", sense with { Data = new(["sense_1"], []),
            CorrectionProposals = [new("sense_2", "translation_mismatch", null, null)] }];
        yield return ["sense", sense with { Data = new(["sense_1"], []),
            CorrectionProposals = [new("sense_2", "meaning_mismatch", "leave", "en")] }];
        yield return ["sense", sense with { Data = new(["sense_1"], []),
            CorrectionProposals = [new("sense_2", "meaning_mismatch", null, "de")] }];

        var translation = TranslationResult();
        yield return ["translation", null!];
        yield return ["translation", translation with { SchemaVersion = "legacy" }];
        yield return ["translation", translation with { Stage = "sense_inventory" }];
        yield return ["translation", translation with { Data = null }];
        yield return ["translation", translation with { CorrectionProposals = null! }];
        yield return ["translation", translation with { Data = new(null!, [NewTranslation()]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], null!) }];
        yield return ["translation", translation with { Data = new(["translation_1"], []) }];
        yield return ["translation", translation with { Data = new(["sense_1"], [NewTranslation()]) }];
        yield return ["translation", translation with { Data = new(["translation_1", "translation_1"], [NewTranslation()]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], [null!]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], [NewTranslation() with { SenseRef = "unknown" }]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], [NewTranslation() with { TranslationLanguage = "de" }]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], [NewTranslation() with { TranslationText = " " }]) }];
        yield return ["translation", translation with { Data = new(["translation_1"], [NewTranslation(), NewTranslation()]) }];
        yield return ["translation", translation with { Data = new(["translation_1"],
            [NewTranslation(), NewTranslation() with { SenseRef = "sense_1", TranslationText = "walk" }]) }];
        yield return ["translation", translation with { Data = new(["translation_1"],
            [NewTranslation(),
                NewTranslation() with { SenseRef = "sense_1", TranslationText = "go" },
                NewTranslation() with { SenseRef = "sense_1", TranslationText = "move" },
                NewTranslation() with { SenseRef = "sense_1", TranslationText = "stroll" }]) }];
        yield return ["translation", translation with { Data = new([], [NewTranslation()]),
            CorrectionProposals = [new("sense_1", "translation_mismatch", null, null)] }];
        yield return ["translation", translation with { Data = new([], [NewTranslation()]),
            CorrectionProposals = [new("translation_1", "meaning_mismatch", null, null)] }];
        yield return ["translation", translation with { Data = new([], [NewTranslation()]),
            CorrectionProposals = [new("translation_1", "translation_mismatch", "gehen", "de")] }];
    }

    [Theory]
    [MemberData(nameof(TargetLookups))]
    public void Minimal_target_lookup_is_validated_without_requiring_a_reference_dictionary(
        bool valid,
        DictionaryAiTargetLookup? lookup)
    {
        var result = TranslationResult() with
        {
            Data = new(["translation_1"], [NewTranslation() with { TargetLookup = lookup }])
        };

        if (valid)
        {
            Contract().ValidateResult(TranslationRequest(), result);
        }
        else
        {
            Assert.Equal("invalid_target_lookup", Assert.Throws<DictionaryAiContractException>(
                () => Contract().ValidateResult(TranslationRequest(), result)).ReasonCode);
        }
    }

    public static IEnumerable<object[]> TargetLookups()
    {
        var lookup = new DictionaryAiTargetLookup("leave", "verb", "word", [new("left", "past")]);
        yield return [true, null!];
        yield return [true, lookup];
        yield return [true, new DictionaryAiTargetLookup("leave", null, null, [])];
        yield return [true, new DictionaryAiTargetLookup("leave", null, "word", [])];
        yield return [false, lookup with { Lemma = " " }];
        yield return [false, lookup with { PartOfSpeechCode = "unknown" }];
        yield return [false, lookup with { PartOfSpeechCode = null }];
        yield return [false, lookup with { EntryKind = null }];
        yield return [false, lookup with { EntryKind = "sentence" }];
        yield return [false, lookup with { Forms = null! }];
        yield return [false, lookup with { Forms = [null!] }];
        yield return [false, lookup with { Forms = [new("have left", "perfect")] }];
        yield return [false, lookup with { Forms = [new("left", "past form")] }];
        yield return [false, lookup with { Forms = [new("left", "past"), new("left", "past")] }];
        yield return [false, lookup with { Forms = [
            new("left", "past"), new("leave", "infinitive"), new("leaves", "present"),
            new("leaving", "present_participle"), new("left", "past_participle")] }];
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("refused", "provider_refusal")]
    [InlineData("invalid_input", "invalid_stage_input")]
    public void Unsuccessful_stages_return_no_additions_or_proposals(string status, string reasonCode)
    {
        var sense = SenseResult() with { Status = status, ReasonCode = reasonCode, Data = null };
        var translation = TranslationResult() with { Status = status, ReasonCode = reasonCode, Data = null };

        Assert.Null(Contract().ReadSenseInventoryResponse(SenseRequest(), Serialize(sense)).Data);
        Assert.Null(Contract().ReadTranslationCompletionResponse(TranslationRequest(), Serialize(translation)).Data);
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
            SenseRequest(), sense with { Data = SenseResult().Data }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
            TranslationRequest(), translation with { ReasonCode = "untrusted_detail" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
            SenseRequest(), sense with { CorrectionProposals = [new("sense_1", "uncertain_content", null, null)] }));
    }

    [Fact]
    public void Not_found_does_not_discard_known_senses_or_misrepresent_translation_uncertainty()
    {
        var result = SenseResult() with { Status = "not_found", ReasonCode = "no_senses_found", Data = null };
        var request = SenseRequest() with { ExistingData = Context() with { Senses = [] } };

        Contract().ValidateResult(request, result);
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(SenseRequest(), result));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
            TranslationRequest(), TranslationResult() with
            {
                Status = "not_found", ReasonCode = "no_senses_found", Data = null
            }));
    }

    [Theory]
    [InlineData("root", "id")]
    [InlineData("data", "grammar")]
    [InlineData("sense", "sourceId")]
    [InlineData("translation", "senseId")]
    [InlineData("lookup", "targetWordId")]
    [InlineData("proposal", "apply")]
    public void Unknown_backend_owned_or_apply_fields_are_rejected_without_exposing_payload(
        string location,
        string field)
    {
        var useSense = location is "root" or "data" or "sense" or "proposal";
        var sense = SenseResult() with { Data = new(["sense_1", "sense_2"], [NewSense()]) };
        if (location == "proposal")
        {
            sense = sense with
            {
                Data = new(["sense_1"], []),
                CorrectionProposals = [new("sense_2", "meaning_mismatch", null, null)]
            };
        }

        var translation = TranslationResult() with { Data = new(["translation_1"],
            [NewTranslation() with { TargetLookup = new("leave", "verb", "word", []) }]) };
        var document = JsonNode.Parse(useSense ? Serialize(sense) : Serialize(translation))!;
        var target = location switch
        {
            "root" => document,
            "data" => document["data"]!,
            "sense" => document["data"]!["newSenses"]![0]!,
            "translation" => document["data"]!["newTranslations"]![0]!,
            "lookup" => document["data"]!["newTranslations"]![0]!["targetLookup"]!,
            _ => document["correctionProposals"]![0]!
        };
        target[field] = "UNTRUSTED_DETAIL";

        var exception = Assert.Throws<DictionaryAiContractException>(() =>
        {
            if (useSense)
            {
                Contract().ReadSenseInventoryResponse(SenseRequest(), document.ToJsonString());
            }
            else
            {
                Contract().ReadTranslationCompletionResponse(TranslationRequest(), document.ToJsonString());
            }
        });

        Assert.Equal("invalid_json", exception.ReasonCode);
        Assert.DoesNotContain("UNTRUSTED_DETAIL", exception.ToString());
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("schemaVersion")]
    [InlineData("stage")]
    [InlineData("status")]
    [InlineData("data")]
    [InlineData("correctionProposals")]
    [InlineData("reasonCode")]
    public void Required_envelope_members_are_not_silently_defaulted(string field)
    {
        var sense = JsonNode.Parse(Serialize(SenseResult()))!;
        sense.AsObject().Remove(field);
        var translation = JsonNode.Parse(Serialize(TranslationResult()))!;
        translation.AsObject().Remove(field);

        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadSenseInventoryResponse(SenseRequest(), sense.ToJsonString()));
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadTranslationCompletionResponse(TranslationRequest(), translation.ToJsonString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"status\":\"completed\",\"status\":\"refused\"}")]
    public void Malformed_duplicate_or_non_object_payloads_fail_closed(string response)
    {
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadSenseInventoryResponse(SenseRequest(), response));
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadTranslationCompletionResponse(TranslationRequest(), response));
    }

    [Fact]
    public void Identity_preserves_case_and_sharp_s_and_rejects_unicode_equivalent_duplicates()
    {
        var result = SenseResult() with
        {
            Data = new(["sense_1", "sense_2"],
                [NewSense() with { DefinitionText = "Masse" }, NewSense() with { DefinitionText = "Maße" }])
        };
        Contract().ValidateResult(SenseRequest(), result);
        var duplicate = result with { Data = new(["sense_1", "sense_2"],
            [NewSense() with { DefinitionText = "café" }, NewSense() with { DefinitionText = "cafe\u0301" }]) };
        Assert.Equal("duplicate_sense", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(SenseRequest(), duplicate)).ReasonCode);

        var translations = TranslationResult() with { Data = new(["translation_1"],
            [NewTranslation(), NewTranslation() with { SenseRef = "sense_1", TranslationText = "leave" }]) };
        Contract().ValidateResult(TranslationRequest(), translations);
    }

    [Fact]
    public void Configuration_and_json_size_are_bounded_without_changing_production_settings()
    {
        var limits = new DictionaryAiEnrichmentLimits(256, 5, 3, 4, 32_768);
        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(limits with { MaxTextLength = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(limits with { MaxSenses = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(limits with { MaxTranslationsPerSense = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(limits with { MaxForms = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(limits with { MaxResponseLength = 0 }));
        Assert.Throws<ArgumentException>(() => new DictionaryAiEnrichmentContract(limits, ["de"], ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiEnrichmentContract(limits, ["de", "en"], []));
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract(limits with { MaxResponseLength = 10 }).ReadSenseInventoryResponse(
                SenseRequest(), Serialize(SenseResult())));
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract(limits with { MaxResponseLength = 10 }).ReadTranslationCompletionResponse(
                TranslationRequest(), Serialize(TranslationResult())));
    }

    [Theory]
    [InlineData("sense", "definitionLanguage")]
    [InlineData("sense", "usageNote")]
    [InlineData("translation", "senseRef")]
    [InlineData("translation", "translationLanguage")]
    [InlineData("translation", "targetLookup")]
    [InlineData("lookup", "forms")]
    [InlineData("form", "formType")]
    [InlineData("proposal", "proposedLanguage")]
    public void Required_nested_members_are_not_silently_defaulted(string location, string field)
    {
        var useSense = location is "sense" or "proposal";
        var sense = SenseResult() with
        {
            Data = new(["sense_1"], [NewSense()]),
            CorrectionProposals = [new("sense_2", "meaning_mismatch", null, null)]
        };
        var translation = TranslationResult() with { Data = new(["translation_1"],
            [NewTranslation() with { TargetLookup = new("leave", "verb", "word", [new("left", "past")]) }]) };
        var document = JsonNode.Parse(useSense ? Serialize(sense) : Serialize(translation))!;
        var target = location switch
        {
            "sense" => document["data"]!["newSenses"]![0]!,
            "translation" => document["data"]!["newTranslations"]![0]!,
            "lookup" => document["data"]!["newTranslations"]![0]!["targetLookup"]!,
            "form" => document["data"]!["newTranslations"]![0]!["targetLookup"]!["forms"]![0]!,
            _ => document["correctionProposals"]![0]!
        };
        target.AsObject().Remove(field);

        Assert.Throws<DictionaryAiContractException>(() =>
        {
            if (useSense)
            {
                Contract().ReadSenseInventoryResponse(SenseRequest(), document.ToJsonString());
            }
            else
            {
                Contract().ReadTranslationCompletionResponse(TranslationRequest(), document.ToJsonString());
            }
        });
    }

    [Fact]
    public void Existing_usable_translations_can_be_accepted_without_any_additions()
    {
        var request = TranslationRequest();
        var second = request.ExistingData.Senses[1] with
        {
            Translations = [new("translation_2", "leave", "en", null, null)]
        };
        request = request with
        {
            ExistingData = request.ExistingData with { Senses = [request.ExistingData.Senses[0], second] }
        };
        var result = TranslationResult() with { Data = new(["translation_1", "translation_2"], []) };

        Contract().ValidateResult(request, result);

        Assert.Empty(result.Data.NewTranslations);
    }

    [Fact]
    public void Empty_new_inventory_cannot_claim_a_successful_sense_assessment()
    {
        var request = SenseRequest() with { ExistingData = Context() with { Senses = [] } };
        var result = SenseResult() with { Data = new([], []) };

        Assert.Equal("incomplete_assessment", Assert.Throws<DictionaryAiContractException>(
            () => Contract().ValidateResult(request, result)).ReasonCode);
    }

    private static DictionaryAiEnrichmentContract Contract(DictionaryAiEnrichmentLimits? limits = null) =>
        new(limits ?? new(256, 5, 3, 4, 32_768), ["de", "en"], ["verb", "noun"]);

    private static DictionaryAiEnrichmentContext Context() => new(
        "lexeme_1", "gehen", "verb", "word",
        [
            new("sense_1", "sich zu Fuß bewegen", "de", null, null, null,
                [new("translation_1", "walk", "en", null, null)]),
            new("sense_2", "einen Ort verlassen", "de", null, null, null, [])
        ]);

    private static DictionaryAiSenseInventoryRequest SenseRequest() =>
        new("ging", "de", "de", "en", "test-profile-v1", Context());

    private static DictionaryAiTranslationCompletionRequest TranslationRequest() =>
        new("ging", "de", "de", "en", "test-profile-v1", Context());

    private static DictionaryAiSenseInventoryResult SenseResult() =>
        new(DictionaryAiEnrichmentContract.SenseInventorySchemaVersion, "sense_inventory",
            "completed", new(["sense_1", "sense_2"], []), [], null);

    private static DictionaryAiTranslationCompletionResult TranslationResult() =>
        new(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion, "translation_completion",
            "completed", new(["translation_1"], [NewTranslation()]), [], null);

    private static DictionaryAiNewSense NewSense() => new("funktionieren", "de", null, null, null);

    private static DictionaryAiNewTranslation NewTranslation() =>
        new("sense_2", "leave", "en", null, null, null);

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    private sealed class FakeSenseProvider(
        DictionaryAiEnrichmentContract contract,
        string responseJson) : IDictionaryAiSenseInventoryProvider
    {
        public Task<DictionaryAiSenseInventoryResult> ReviewAsync(
            DictionaryAiSenseInventoryRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(contract.ReadSenseInventoryResponse(request, responseJson));
        }
    }

    private sealed class FakeTranslationProvider(
        DictionaryAiEnrichmentContract contract,
        string responseJson) : IDictionaryAiTranslationCompletionProvider
    {
        public Task<DictionaryAiTranslationCompletionResult> CompleteAsync(
            DictionaryAiTranslationCompletionRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(contract.ReadTranslationCompletionResponse(request, responseJson));
        }
    }
}
