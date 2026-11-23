using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiPronunciationContractTests
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ";

    [Fact]
    public async Task Fake_provider_preserves_context_and_returns_learning_language_IPA_not_audio()
    {
        var request = Request() with { QueryText = "going", QueryLanguage = "en" };
        var before = Serialize(request);
        IDictionaryAiPronunciationProvider provider = new FakeProvider(Serialize(Result()));

        var result = await provider.EnrichAsync(request);

        var addition = Assert.Single(result.Data!.NewPronunciations);
        Assert.Equal("de", addition.Language);
        Assert.Equal("form_1", addition.FormRef);
        Assert.NotNull(addition.MaterialDifferenceNote);
        Assert.Equal(before, Serialize(request));
    }

    [Theory]
    [InlineData("[ˈɡeːən]")]
    [InlineData("/ˈɡeːən/")]
    [InlineData("ˈɡeːən")]
    [InlineData("[ˈɡeˑn]")]
    [InlineData("[ɡəˈɡaŋən]")]
    [InlineData("[ˈaʊ̯fˌɡeːən]")]
    [InlineData("[ˈɡeː.n̩]")]
    [InlineData("[t͡s]")]
    [InlineData("[t͜s]")]
    [InlineData("[ã]")]
    [InlineData("[ã]")]
    [InlineData("[ʁ̥]")]
    [InlineData("[ˈɡeːən ˈleʁnən]")]
    public void Configured_IPA_shape_supports_segments_stress_length_boundaries_and_diacritics(string ipa)
    {
        var request = EmptyRequest();
        Contract().ReadResponse(request, Serialize(BaseResult(ipa)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("[]")]
    [InlineData("//")]
    [InlineData("[ ]")]
    [InlineData("[ ˈɡeːən]")]
    [InlineData("[ˈɡeːən ]")]
    [InlineData("[ˈɡeːən/")]
    [InlineData("[[ɡeːn]]")]
    [InlineData("ɡeːn/")]
    [InlineData("[ɡeːn")]
    [InlineData("[ɡeːn\n]")]
    [InlineData("[ɡe\u200bːn]")]
    [InlineData("[a1]")]
    [InlineData("[a😀]")]
    [InlineData("[a漢]")]
    [InlineData("[a<em>n]")]
    [InlineData("https://example.invalid/ipa")]
    [InlineData("IPA: gehen")]
    [InlineData("[ːa]")]
    [InlineData("[ˈˌa]")]
    [InlineData("[aˈ]")]
    [InlineData("[aːː]")]
    [InlineData("[a..n]")]
    [InlineData("[a  n]")]
    [InlineData("[a.]")]
    [InlineData("[.a]")]
    [InlineData("[͡a]")]
    [InlineData("[a͡]")]
    [InlineData("[a͡ˈn]")]
    [InlineData("[aː͡n]")]
    [InlineData("[̩a]")]
    [InlineData("[n̩̩]")]
    [InlineData("\ud800")]
    public void Malformed_or_out_of_policy_IPA_is_rejected(string? ipa)
    {
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(EmptyRequest(), BaseResult(ipa!)));
    }

    [Fact]
    public void A_completed_candidate_requires_lexeme_IPA_not_only_a_form_or_audio_only_legacy_row()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with
        {
            Pronunciations = [request.ExistingData.Pronunciations[0] with { Ipa = null }]
        } };
        Assert.Equal("missing_lexeme_ipa", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(request, Result())).ReasonCode);

        var result = Result();
        result = result with { Data = result.Data! with
        {
            NewPronunciations = [NewBase("[ˈɡeːn]"), NewForm()]
        } };
        Contract().ValidateResult(request, result);
        Assert.Null(request.ExistingData.Pronunciations[0].Ipa);
    }

    [Fact]
    public void Candidate_order_does_not_change_lexeme_or_form_coverage()
    {
        var result = BaseResult("[ˈɡeːən]");
        result = result with { Data = result.Data! with { NewPronunciations = [
            NewForm(), NewBase("[ˈɡeːən]")
        ] } };
        Contract().ValidateResult(EmptyRequest(), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("reason\n")]
    public void New_form_pronunciation_requires_a_bounded_material_difference_note(string? note)
    {
        var result = Result();
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            result with { Data = result.Data! with { NewPronunciations = [
                NewForm() with { MaterialDifferenceNote = note }
            ] } }));
    }

    [Fact]
    public void Cosmetic_IPA_delimiters_do_not_justify_a_form_specific_addition()
    {
        var result = Result();
        result = result with { Data = result.Data! with { NewPronunciations = [
            NewForm() with { Ipa = "/ˈɡeːən/" }
        ] } };
        Assert.Equal("invalid_form_justification", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(Request(), result)).ReasonCode);
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(
            EmptyRequest(), BaseResult("[ˈɡeːən]") with
            {
                Data = new([], [NewBase("[ˈɡeːən]") with { MaterialDifferenceNote = "form note" }])
            }));
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Invalid_requests_and_cross_owner_references_are_rejected(DictionaryAiPronunciationRequest request) =>
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(request));

    public static IEnumerable<object[]> InvalidRequests()
    {
        var request = Request();
        var context = request.ExistingData;
        var lexeme = context.Lexeme;
        yield return [null!];
        yield return [request with { ExistingData = null! }];
        yield return [request with { QueryText = "" }];
        yield return [request with { QueryLanguage = "fr" }];
        yield return [request with { ReferenceLanguage = "de" }];
        yield return [request with { LearningLanguage = "en", ReferenceLanguage = "de" }];
        yield return [request with { CompletenessProfileVersion = " " }];
        yield return [request with { ExistingData = context with { Lexeme = null! } }];
        yield return [request with { ExistingData = context with { Lexeme = lexeme with { PartOfSpeechCode = "noun" } } }];
        yield return [request with { ExistingData = context with { Lexeme = lexeme with { LexemeRef = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" } } }];
        yield return [request with { ExistingData = context with { Lexeme = lexeme with { Senses = [] } } }];
        yield return [request with { ExistingData = context with { Lexeme = lexeme with { Senses = [null!] } } }];
        yield return [request with { ExistingData = context with { Lexeme = lexeme with { EntryKind = "sentence" } } }];
        yield return [request with { ExistingData = context with { Forms = null! } }];
        yield return [request with { ExistingData = context with { Forms = [null!] } }];
        yield return [request with { ExistingData = context with { Forms = [new("sense_1", "geht")] } }];
        yield return [request with { ExistingData = context with { Forms = [new("form_1", "geht"), new("form_1", "ging")] } }];
        yield return [request with { ExistingData = context with { Forms = [new("form_1", " ")] } }];
        yield return [request with { ExistingData = context with { Pronunciations = null! } }];
        yield return [request with { ExistingData = context with { Pronunciations = [null!] } }];
        var pronunciation = context.Pronunciations[0];
        foreach (var invalid in new DictionaryAiExistingPronunciation[]
        {
            pronunciation with { Reference = "lexeme_1" },
            pronunciation with { Reference = "form_1" },
            pronunciation with { Reference = "sense_1" },
            pronunciation with { Reference = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" },
            pronunciation with { FormRef = "foreign" },
            pronunciation with { FormRef = "form_1" },
            pronunciation with { Text = "Gehen" },
            pronunciation with { Language = "en" },
            pronunciation with { Ipa = "" },
            pronunciation with { Accent = "" },
            pronunciation with { Region = "x\n" }
        })
        {
            yield return [request with { ExistingData = context with { Pronunciations = [invalid] } }];
        }

        yield return [request with { ExistingData = context with { Pronunciations = [pronunciation, pronunciation] } }];
    }

    [Theory]
    [MemberData(nameof(InvalidAdditions))]
    public void New_pronunciations_cannot_change_language_scope_or_reference_ownership(DictionaryAiNewPronunciation addition)
    {
        var result = Result();
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(Request(), result with { Data = result.Data! with { NewPronunciations = [addition] } }));
    }

    public static IEnumerable<object[]> InvalidAdditions()
    {
        var addition = NewForm();
        yield return [null!];
        yield return [addition with { FormRef = "foreign" }];
        yield return [addition with { FormRef = "sense_1" }];
        yield return [addition with { FormRef = "lexeme_1" }];
        yield return [addition with { FormRef = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" }];
        yield return [addition with { Text = "gehen" }];
        yield return [addition with { Text = "Geht" }];
        yield return [addition with { Text = " geht" }];
        yield return [addition with { Language = "en" }];
        yield return [addition with { Accent = "" }];
        yield return [addition with { Region = " " }];
        yield return [addition with { Ipa = null! }];
        yield return [addition with { Ipa = "[ɡeːt]\n" }];
    }

    [Fact]
    public void Exact_existing_and_NFC_delimiter_duplicates_cannot_be_new_rows_with_different_metadata()
    {
        var request = Request();
        var result = Result();
        Assert.Equal("duplicate_pronunciation", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(request, result with { Data = result.Data! with { NewPronunciations = [
                NewBase("/ˈɡeːən/") with { Accent = "other", Region = "AT" }
            ] } })).ReasonCode);

        Assert.Equal("duplicate_pronunciation", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(EmptyRequest(), BaseResult("[ã]") with
            {
                Data = new([], [NewBase("[ã]"), NewBase("/ã/")])
            })).ReasonCode);
    }

    [Fact]
    public void Distinct_IPA_variants_preserve_accent_and_region_without_claiming_human_verification()
    {
        var result = Result();
        result = result with { Data = result.Data! with { NewPronunciations = [
            NewBase("[ˈɡeːn]") with { Accent = "colloquial", Region = "DE" }
        ] } };
        Contract().ValidateResult(Request(), result);
        Assert.Equal("colloquial", result.Data.NewPronunciations[0].Accent);
        Assert.Equal("DE", result.Data.NewPronunciations[0].Region);
    }

    [Fact]
    public void Existing_duplicates_are_preserved_and_only_flagged_for_review()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with { Pronunciations = [
            request.ExistingData.Pronunciations[0],
            request.ExistingData.Pronunciations[0] with { Reference = "pronunciation_2" }
        ] } };
        var before = Serialize(request);
        var result = Result() with
        {
            CorrectionProposals = [new("pronunciation_2", "suspected_duplicate", null, null)]
        };
        Contract().ValidateResult(request, result);
        Assert.Equal(before, Serialize(request));
        Assert.Equal(2, request.ExistingData.Pronunciations.Count);
    }

    [Fact]
    public void Legacy_malformed_IPA_can_be_reviewed_but_cannot_be_accepted_as_valid_IPA()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with { Pronunciations = [
            request.ExistingData.Pronunciations[0] with { Ipa = "legacy: unknown" }
        ] } };
        var before = Serialize(request);
        Contract().ValidateRequest(request);
        Assert.Equal("invalid_accepted_pronunciation", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(request, Result())).ReasonCode);
        var result = BaseResult("[ˈɡeːən]") with
        {
            CorrectionProposals = [new("pronunciation_1", "pronunciation_mismatch", null, null)]
        };
        Contract().ValidateResult(request, result);
        Assert.Equal(before, Serialize(request));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("duplicate")]
    [InlineData("overlap")]
    [InlineData("wrong_stage")]
    [InlineData("wrong_scope")]
    [InlineData("replacement")]
    public void Existing_pronunciation_accounting_is_exact_and_proposals_are_flags_only(string kind)
    {
        var result = Result();
        result = kind switch
        {
            "missing" => result with { Data = result.Data! with { AcceptedPronunciationRefs = [] } },
            "foreign" => result with { Data = result.Data! with { AcceptedPronunciationRefs = ["foreign"] } },
            "duplicate" => result with { Data = result.Data! with { AcceptedPronunciationRefs = ["pronunciation_1", "pronunciation_1"] } },
            "overlap" => result with { CorrectionProposals = [new("pronunciation_1", "uncertain_content", null, null)] },
            "wrong_stage" => result with
            {
                Data = result.Data! with { AcceptedPronunciationRefs = [] },
                CorrectionProposals = [new("pronunciation_1", "grammar_mismatch", null, null)]
            },
            "wrong_scope" => result with
            {
                Data = result.Data! with { AcceptedPronunciationRefs = [] },
                CorrectionProposals = [new("form_1", "pronunciation_mismatch", null, null)]
            },
            _ => result with
            {
                Data = result.Data! with { AcceptedPronunciationRefs = [] },
                CorrectionProposals = [new("pronunciation_1", "pronunciation_mismatch", "[ˈɡeːən]", "de")]
            }
        };
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(), result));
    }

    [Fact]
    public void Text_ownership_uses_case_sensitive_NFC_without_mutating_input()
    {
        var request = EmptyRequest();
        request = request with { ExistingData = request.ExistingData with
        {
            Lexeme = request.ExistingData.Lexeme with { Lemma = "géh" }
        } };
        var result = BaseResult("[ɡeː]");
        result = result with { Data = new([], [NewBase("[ɡeː]") with { Text = "ge\u0301h" }]) };
        var before = Serialize(result);
        Contract().ValidateResult(request, result);
        Assert.Equal(before, Serialize(result));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(request,
            result with { Data = new([], [NewBase("[ɡeː]") with { Text = "Géh" }]) }));
    }

    [Theory]
    [InlineData("uncertain", "insufficient_confidence")]
    [InlineData("invalid_input", "invalid_stage_input")]
    [InlineData("refused", "provider_refusal")]
    public void Non_completed_results_have_fixed_reasons_without_candidate_data_or_proposals(string status, string reason)
    {
        var result = Result() with { Status = status, ReasonCode = reason, Data = null };
        Contract().ReadResponse(Request(), Serialize(result));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            result with { Data = Result().Data }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            result with { ReasonCode = "raw provider reason" }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            result with { CorrectionProposals = [new("pronunciation_1", "uncertain_content", null, null)] }));
    }

    [Theory]
    [InlineData("schemaVersion", "wrong")]
    [InlineData("stage", "pronunciations")]
    [InlineData("status", "not_found")]
    [InlineData("status", "complete")]
    [InlineData("reasonCode", "provider_refusal")]
    public void Invalid_envelopes_cannot_claim_completion_or_another_stage(string name, string value)
    {
        var root = JsonNode.Parse(Serialize(Result()))!;
        root[name] = value;
        Assert.Throws<DictionaryAiContractException>(() => Contract().ReadResponse(Request(), root.ToJsonString()));
    }

    [Theory]
    [InlineData("id")]
    [InlineData("wordFormId")]
    [InlineData("senseRef")]
    [InlineData("languageId")]
    [InlineData("sourceId")]
    [InlineData("normalizedText")]
    [InlineData("audioUrl")]
    [InlineData("audioFormat")]
    [InlineData("coverageStatus")]
    [InlineData("reviewStatus")]
    [InlineData("translations")]
    public void Strict_JSON_rejects_backend_owned_audio_and_other_stage_fields(string name)
    {
        var root = JsonNode.Parse(Serialize(Result()))!;
        root["data"]!["newPronunciations"]![0]![name] = "untrusted";
        var exception = Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadResponse(Request(), root.ToJsonString()));
        Assert.Equal("invalid_json", exception.ReasonCode);
        Assert.Null(exception.InnerException);
        Assert.Equal("The dictionary AI contract was rejected.", exception.Message);
    }

    [Fact]
    public void Strict_JSON_rejects_missing_members_nulls_wrong_types_case_duplicates_and_depth()
    {
        var valid = Serialize(Result());
        var invalid = new List<string> { "", "null", "[]", "not json", valid + " extra" };
        foreach (var name in new[] { "schemaVersion", "stage", "status", "data", "correctionProposals", "reasonCode" })
        {
            var clone = JsonNode.Parse(valid)!.AsObject();
            clone.Remove(name);
            invalid.Add(clone.ToJsonString());
        }

        foreach (var name in new[] { "data", "correctionProposals" })
        {
            var clone = JsonNode.Parse(valid)!;
            clone[name] = null;
            invalid.Add(clone.ToJsonString());
        }

        var missingNested = JsonNode.Parse(valid)!;
        missingNested["data"]!["newPronunciations"]![0]!.AsObject().Remove("accent");
        invalid.Add(missingNested.ToJsonString());
        var nullNested = JsonNode.Parse(valid)!;
        nullNested["data"]!["newPronunciations"]![0] = null;
        invalid.Add(nullNested.ToJsonString());
        var wrongType = JsonNode.Parse(valid)!;
        wrongType["data"]!["newPronunciations"]![0]!["ipa"] = 123;
        invalid.Add(wrongType.ToJsonString());
        var wrongCase = JsonNode.Parse(valid)!.AsObject();
        wrongCase["Status"] = wrongCase["status"]!.DeepClone();
        wrongCase.Remove("status");
        invalid.Add(wrongCase.ToJsonString());
        invalid.Add(valid.Replace("\"status\":\"completed\"", "\"status\":\"completed\",\"status\":\"completed\""));
        invalid.Add(new string('[', 17) + "0" + new string(']', 17));
        foreach (var json in invalid)
        {
            var exception = Assert.Throws<DictionaryAiContractException>(() => Contract().ReadResponse(Request(), json));
            Assert.Null(exception.InnerException);
        }

        var duplicateNested = valid.Replace("\"formRef\":\"form_1\"", "\"formRef\":\"form_1\",\"formRef\":null");
        Assert.Equal("duplicate_property", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ReadResponse(Request(), duplicateNested)).ReasonCode);
    }

    [Fact]
    public void Direct_null_results_and_data_arrays_are_rejected_safely()
    {
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(), null!));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            Result() with { CorrectionProposals = null! }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            Result() with { Data = new(null!, []) }));
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(Request(),
            Result() with { Data = new(["pronunciation_1"], null!) }));
    }

    [Fact]
    public void Bounds_are_explicit_positive_and_preserve_existing_rows_when_flagged()
    {
        var limits = Limits();
        foreach (var invalid in new[]
        {
            limits with { MaxTextLength = 0 }, limits with { MaxSenses = 0 },
            limits with { MaxForms = 0 }, limits with { MaxProfiles = 0 },
            limits with { MaxParadigmSlots = 0 }, limits with { MaxAlternatives = 0 },
            limits with { MaxComplements = 0 }, limits with { MaxRelationsPerAssessment = 0 },
            limits with { MaxResponseLength = 0 }
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Contract(invalid));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => Contract(maxPronunciations: 0));
        Assert.Throws<ArgumentNullException>(() => new DictionaryAiPronunciationContract(null!, 6, Alphabet, ["de", "en"], ["verb"]));
        Assert.Throws<DictionaryAiContractException>(() => Contract(limits with { MaxTextLength = 2 }).ValidateRequest(Request()));
        Assert.Throws<DictionaryAiContractException>(() => Contract(limits with { MaxForms = 1 }).ValidateRequest(Request()));
        Assert.Throws<DictionaryAiContractException>(() => Contract(limits with { MaxResponseLength = 10 })
            .ReadResponse(Request(), Serialize(Result())));
        Assert.Throws<DictionaryAiContractException>(() => Contract(maxPronunciations: 1).ValidateResult(Request(), Result()));

        var request = Request();
        request = request with { ExistingData = request.ExistingData with { Pronunciations = [
            request.ExistingData.Pronunciations[0],
            request.ExistingData.Pronunciations[0] with { Reference = "pronunciation_2" }
        ] } };
        Assert.Throws<DictionaryAiContractException>(() => Contract(maxPronunciations: 1).ValidateRequest(request));
        var result = BaseResult("[ˈɡeːn]") with
        {
            CorrectionProposals = [new("pronunciation_1", "uncertain_content", null, null)]
        };
        Assert.Throws<DictionaryAiContractException>(() => Contract(maxPronunciations: 1).ValidateResult(Request(), result));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a1")]
    [InlineData("a/")]
    [InlineData("aˈ")]
    [InlineData("aː")]
    [InlineData("a😀")]
    public void The_phonetic_alphabet_must_be_trusted_letter_configuration_not_provider_output(string alphabet) =>
        Assert.Throws<ArgumentException>(() => new DictionaryAiPronunciationContract(
            Limits(), 6, alphabet, ["de", "en"], ["verb"]));

    [Fact]
    public void Trusted_configuration_is_required_and_copied_before_any_response()
    {
        Assert.Throws<ArgumentNullException>(() => new DictionaryAiPronunciationContract(
            Limits(), 6, null!, ["de", "en"], ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiPronunciationContract(
            Limits(), 6, Alphabet, ["de"], ["verb"]));
        Assert.Throws<ArgumentException>(() => new DictionaryAiPronunciationContract(
            Limits(), 6, Alphabet, ["de", "en"], [" "]));
        var letters = Alphabet.ToCharArray();
        var contract = new DictionaryAiPronunciationContract(Limits(), 6, letters, ["de", "en"], ["verb"]);
        Array.Fill(letters, 'z');
        contract.ValidateResult(EmptyRequest(), BaseResult("[ˈɡeːən]"));
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiPronunciationContract(
            Limits(), 6, "a", ["de", "en"], ["verb"]).ValidateResult(EmptyRequest(), BaseResult("[ˈɡeːən]")));
    }

    [Fact]
    public async Task Fake_provider_honors_cancellation_without_live_access()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        IDictionaryAiPronunciationProvider provider = new FakeProvider(Serialize(Result()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.EnrichAsync(Request(), cancellation.Token));
    }

    [Fact]
    public void Existing_lexeme_IPA_is_sufficient_without_generating_IPA_for_every_form()
    {
        var result = Result();
        result = result with { Data = result.Data! with { NewPronunciations = [] } };
        Contract().ValidateResult(Request(), result);
        Assert.Empty(result.Data.NewPronunciations);
    }

    [Fact]
    public void Accepted_form_IPA_cannot_replace_required_lexeme_IPA()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with { Pronunciations = [
            request.ExistingData.Pronunciations[0] with { FormRef = "form_1", Text = "geht", Ipa = "[ɡeːt]" }
        ] } };
        var result = Result();
        result = result with { Data = result.Data! with { NewPronunciations = [] } };
        Assert.Equal("missing_lexeme_ipa", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(request, result)).ReasonCode);
        Contract().ValidateResult(request,
            result with { Data = result.Data! with { NewPronunciations = [NewBase("[ˈɡeːən]")] } });
    }

    [Fact]
    public void A_flagged_existing_pronunciation_cannot_be_readded_as_a_metadata_replacement()
    {
        var result = BaseResult("/ˈɡeːən/") with
        {
            CorrectionProposals = [new("pronunciation_1", "pronunciation_mismatch", null, null)]
        };
        Assert.Equal("duplicate_pronunciation", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(Request(), result)).ReasonCode);
    }

    [Fact]
    public void Oversized_sense_inventory_and_pronunciation_text_are_rejected_without_truncation()
    {
        var request = Request();
        request = request with { ExistingData = request.ExistingData with { Lexeme = request.ExistingData.Lexeme with
        {
            Senses = [
                new("sense_1", null, null, null, null, null),
                new("sense_2", null, null, null, null, null)
            ]
        } } };
        Assert.Throws<DictionaryAiContractException>(() =>
            Contract(Limits() with { MaxSenses = 1 }).ValidateRequest(request));
        var result = BaseResult("[" + new string('a', 161) + "]");
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(EmptyRequest(), result));
    }

    private static DictionaryAiComponentLimits Limits() => new(160, 3, 4, 3, 100, 4, 6, 3, 30000);

    private static DictionaryAiPronunciationContract Contract(
        DictionaryAiComponentLimits? limits = null, int maxPronunciations = 6) =>
        new(limits ?? Limits(), maxPronunciations, Alphabet, ["de", "en"], ["verb", "noun"]);

    private static DictionaryAiPronunciationRequest Request() => new(
        "gehen", "de", "de", "en", "de-verb-v1",
        new(new("lexeme_1", "gehen", "verb", "word",
            [new("sense_1", "sich zu Fuss bewegen", "de", null, null, null)]),
            [new("form_1", "geht"), new("form_2", "ging")],
            [new("pronunciation_1", null, "gehen", "de", "[ˈɡeːən]", "standard", "DE")]));

    private static DictionaryAiPronunciationRequest EmptyRequest()
    {
        var request = Request();
        return request with { ExistingData = request.ExistingData with { Pronunciations = [] } };
    }

    private static DictionaryAiNewPronunciation NewBase(string ipa) => new(null, "gehen", "de", ipa, null, null, null);

    private static DictionaryAiNewPronunciation NewForm() => new(
        "form_1", "geht", "de", "[ɡeːt]", null, null, "A different spoken form requires form-specific IPA.");

    private static DictionaryAiPronunciationResult Result() => new(
        DictionaryAiPronunciationContract.SchemaVersion, "pronunciation", "completed",
        new(["pronunciation_1"], [NewForm()]), [], null);

    private static DictionaryAiPronunciationResult BaseResult(string ipa) => new(
        DictionaryAiPronunciationContract.SchemaVersion, "pronunciation", "completed",
        new([], [NewBase(ipa)]), [], null);

    private static string Serialize<T>(T value) =>
        JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private sealed class FakeProvider(string responseJson) : IDictionaryAiPronunciationProvider
    {
        public Task<DictionaryAiPronunciationResult> EnrichAsync(
            DictionaryAiPronunciationRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Contract().ReadResponse(request, responseJson));
        }
    }
}
