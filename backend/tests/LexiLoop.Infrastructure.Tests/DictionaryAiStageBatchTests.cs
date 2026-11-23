using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiStageBatchTests
{
    [Fact]
    public async Task Fake_providers_validate_all_six_stages_and_preserve_backend_handoffs_without_persistence()
    {
        var batch = Batch();
        var before = Json(batch);
        var providers = new Providers(batch);
        var actual = batch with
        {
            QueryResult = await ((IDictionaryAiQueryResolutionProvider)providers).ResolveAsync(batch.QueryRequest!),
            SenseResult = await ((IDictionaryAiSenseInventoryProvider)providers).ReviewAsync(batch.SenseRequest),
            TranslationResult = await ((IDictionaryAiTranslationCompletionProvider)providers).CompleteAsync(batch.TranslationRequest),
            GrammarResult = await ((IDictionaryAiGrammarProvider)providers).EnrichAsync(batch.GrammarRequest),
            RelationsResult = await ((IDictionaryAiLexicalRelationsProvider)providers).EnrichAsync(batch.RelationsRequest),
            PronunciationResult = await ((IDictionaryAiPronunciationProvider)providers).EnrichAsync(batch.PronunciationRequest)
        };
        Contract().Validate(actual);
        Assert.Equal(new[] { "query", "senses", "translations", "grammar", "relations", "pronunciation" }, providers.Calls);
        Assert.Equal(before, Json(batch));
        Assert.Equal(2, actual.TranslationRequest.ExistingData.Senses.Count);
        Assert.Equal(2, actual.PronunciationRequest.ExistingData.Forms.Count);
    }

    [Fact]
    public void Canonical_query_hit_skips_stage_zero_and_preserves_existing_corrections_as_proposals()
    {
        var batch = Batch();
        batch = batch with
        {
            QueryRequest = null, QueryResult = null,
            SenseResult = batch.SenseResult with
            {
                Data = batch.SenseResult.Data! with { AcceptedSenseRefs = [] },
                CorrectionProposals = [new("sense_1", "meaning_mismatch", "different meaning", "de")]
            }
        };
        var before = Json(batch);
        Contract().Validate(batch);
        Assert.Equal(before, Json(batch));
        Assert.Equal("sich bewegen", batch.TranslationRequest.ExistingData.Senses[0].DefinitionText);
    }

    [Theory]
    [InlineData("query_roles")]
    [InlineData("translation_roles")]
    [InlineData("grammar_lexeme")]
    [InlineData("relation_sense")]
    [InlineData("pronunciation_form")]
    [InlineData("missing_new_form")]
    [InlineData("reserved_ref")]
    [InlineData("changed_existing_definition")]
    [InlineData("wrong_candidate")]
    [InlineData("partial_query")]
    [InlineData("incomplete_stage")]
    public void Valid_individual_stages_cannot_hide_cross_stage_scope_changes(string kind)
    {
        var batch = Batch();
        batch = kind switch
        {
            "query_roles" => batch with { QueryRequest = batch.QueryRequest! with { CompletenessProfileVersion = "other-v1" } },
            "translation_roles" => batch with { TranslationRequest = batch.TranslationRequest with { QueryText = "other query" } },
            "grammar_lexeme" => batch with { GrammarRequest = batch.GrammarRequest with
            {
                ExistingData = batch.GrammarRequest.ExistingData with
                {
                    Lexeme = batch.GrammarRequest.ExistingData.Lexeme with { LexemeRef = "lexeme_2" }
                }
            } },
            "relation_sense" => batch with { RelationsRequest = batch.RelationsRequest with
            {
                ExistingData = batch.RelationsRequest.ExistingData with
                {
                    Lexeme = batch.RelationsRequest.ExistingData.Lexeme with
                    {
                        Senses = [
                            batch.RelationsRequest.ExistingData.Lexeme.Senses[0],
                            batch.RelationsRequest.ExistingData.Lexeme.Senses[1] with { DefinitionText = "changed" }
                        ]
                    }
                }
            } },
            "pronunciation_form" => batch with { PronunciationRequest = batch.PronunciationRequest with
            {
                ExistingData = batch.PronunciationRequest.ExistingData with
                {
                    Forms = [new("form_1", "other"), new("form_2", "ging")]
                }
            } },
            "missing_new_form" => batch with { PronunciationRequest = batch.PronunciationRequest with
            {
                ExistingData = batch.PronunciationRequest.ExistingData with { Forms = [new("form_1", "geht")] }
            } },
            "reserved_ref" => batch with { PronunciationRequest = batch.PronunciationRequest with
            {
                ExistingData = batch.PronunciationRequest.ExistingData with
                {
                    Forms = [new("form_1", "geht"), new("profile_1", "ging")]
                }
            } },
            "changed_existing_definition" => batch with { TranslationRequest = batch.TranslationRequest with
            {
                ExistingData = batch.TranslationRequest.ExistingData with
                {
                    Senses = [
                        batch.TranslationRequest.ExistingData.Senses[0] with { DefinitionText = "rewritten" },
                        batch.TranslationRequest.ExistingData.Senses[1]
                    ]
                }
            } },
            "wrong_candidate" => batch with { QueryResult = batch.QueryResult! with
            {
                Data = new("word", [new("kommen", "verb", "word", "reference_translation", "going")])
            } },
            "partial_query" => batch with { QueryRequest = null },
            _ => batch with { GrammarResult = batch.GrammarResult with
            {
                Status = "uncertain", Data = null, ReasonCode = "insufficient_confidence"
            } }
        };
        Assert.Equal("invalid_stage_handoff", Assert.Throws<DictionaryAiContractException>(() => Contract().Validate(batch)).ReasonCode);
    }

    private static DictionaryAiStageBatch Batch()
    {
        var oldSense = new DictionaryAiSenseContext("sense_1", "sich bewegen", "de", null, null, null,
            [new("translation_1", "go", "en", null, null)]);
        var added = new DictionaryAiSenseContext("sense_2", "einen Ort verlassen", "de", null, null, null, []);
        var initial = new DictionaryAiEnrichmentContext("lexeme_1", "gehen", "verb", "word", [oldSense]);
        var after = initial with { Senses = [oldSense, added] };
        var context = new DictionaryAiComponentContext("lexeme_1", "gehen", "verb", "word",
            after.Senses.Select(sense => new DictionaryAiComponentSense(sense.Reference, sense.DefinitionText,
                sense.DefinitionLanguage, sense.UsageNote, sense.RegisterLabel, sense.DomainLabel)).ToArray());
        return new(
            new("going", "en", "de", "en", "de-verb-v1", []),
            new(DictionaryAiQueryResolutionContract.SchemaVersion, "query_resolution", "completed",
                new("word", [new("gehen", "verb", "word", "reference_translation", "going")]), [], null),
            new("going", "en", "de", "en", "de-verb-v1", initial),
            new(DictionaryAiEnrichmentContract.SenseInventorySchemaVersion, "sense_inventory", "completed",
                new(["sense_1"], [new("einen Ort verlassen", "de", null, null, null)]), [], null),
            new("going", "en", "de", "en", "de-verb-v1", after),
            new(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion, "translation_completion", "completed",
                new(["translation_1"], [new("sense_2", "leave", "en", null, null, null)]), [], null),
            new("going", "en", "de", "en", "de-verb-v1",
                new(context, [new("form_1", new("geht", "present", null, null, null, null))],
                    [new("profile_1", "verb", new([], [], [], []))])),
            new(DictionaryAiGrammarContract.SchemaVersion, "grammar_morphology", "completed",
                new(["form_1"], ["profile_1"], [new("ging", "preterite", null, null, null, null)],
                    new([new("conjugation_class", "known", ["strong"], null)], [], [], [])), [], null),
            new("going", "en", "de", "en", "de-verb-v1", new(context, [])),
            new(DictionaryAiLexicalRelationsContract.SchemaVersion, "lexical_relations", "completed",
                new([
                    new("sense_1", "synonym", "assessed", [], [new("laufen", "de", null, null)]),
                    new("sense_1", "antonym", "assessed", [], []),
                    new("sense_2", "synonym", "assessed", [], []),
                    new("sense_2", "antonym", "assessed", [], [])
                ]), [], null),
            new("going", "en", "de", "en", "de-verb-v1",
                new(context, [new("form_1", "geht"), new("form_2", "ging")], [])),
            new(DictionaryAiPronunciationContract.SchemaVersion, "pronunciation", "completed",
                new([], [new(null, "gehen", "de", "[ˈɡeːən]", null, null, null)]), [], null));
    }

    private static DictionaryAiComponentLimits Limits() => new(160, 4, 8, 4, 100, 4, 6, 4, 30000);
    private static DictionaryAiQueryResolutionContract Query() => new(new(160, 160, 5, 30000), ["de", "en"], ["verb"]);
    private static DictionaryAiEnrichmentContract Enrichment() => new(new(160, 4, 4, 8, 30000), ["de", "en"], ["verb"]);
    private static DictionaryAiGrammarContract Grammar() => new(Limits(), ["de", "en"], ["verb"]);
    private static DictionaryAiLexicalRelationsContract Relations() => new(Limits(), ["de", "en"], ["verb"]);
    private static DictionaryAiPronunciationContract Pronunciation() => new(Limits(), 8,
        "abcdefghijklmnopqrstuvwxyzɡə", ["de", "en"], ["verb"]);

    private static DictionaryAiStageBatchContract Contract() => new(Query(), Enrichment(), Grammar(), Relations(), Pronunciation());
    private static string Json<T>(T value) => JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private sealed class Providers(DictionaryAiStageBatch batch) :
        IDictionaryAiQueryResolutionProvider, IDictionaryAiSenseInventoryProvider,
        IDictionaryAiTranslationCompletionProvider, IDictionaryAiGrammarProvider,
        IDictionaryAiLexicalRelationsProvider, IDictionaryAiPronunciationProvider
    {
        public List<string> Calls { get; } = [];

        public Task<DictionaryAiQueryResolutionResult> ResolveAsync(
            DictionaryAiQueryResolutionRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("query");
            return Task.FromResult(Query().ReadResponse(request, Json(batch.QueryResult)));
        }

        public Task<DictionaryAiSenseInventoryResult> ReviewAsync(
            DictionaryAiSenseInventoryRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("senses");
            return Task.FromResult(Enrichment().ReadSenseInventoryResponse(request, Json(batch.SenseResult)));
        }

        public Task<DictionaryAiTranslationCompletionResult> CompleteAsync(
            DictionaryAiTranslationCompletionRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("translations");
            return Task.FromResult(Enrichment().ReadTranslationCompletionResponse(request, Json(batch.TranslationResult)));
        }

        public Task<DictionaryAiGrammarResult> EnrichAsync(
            DictionaryAiGrammarRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("grammar");
            return Task.FromResult(Grammar().ReadResponse(request, Json(batch.GrammarResult)));
        }

        public Task<DictionaryAiLexicalRelationsResult> EnrichAsync(
            DictionaryAiLexicalRelationsRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("relations");
            return Task.FromResult(Relations().ReadResponse(request, Json(batch.RelationsResult)));
        }

        public Task<DictionaryAiPronunciationResult> EnrichAsync(
            DictionaryAiPronunciationRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add("pronunciation");
            return Task.FromResult(Pronunciation().ReadResponse(request, Json(batch.PronunciationResult)));
        }
    }
}
