using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.EntityFrameworkCore;
using static LexiLoop.Infrastructure.Tests.DictionaryRuntimeTestDatabase;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiRuntimePostgresTests
{
    [DictionaryPostgresFact]
    public async Task Cold_miss_commits_core_then_returns_a_PostgreSQL_reread_without_personal_state()
    {
        var database = await CreateAsync();
        using var rig = database.Rig();
        var response = await rig.Service.ResolveAsync(Request);
        Assert.Equal("resolved", response.Status);
        Assert.Equal("gehen", Assert.Single(response.Matches).Word.Text);
        Assert.Equal("go", Assert.Single(Assert.Single(response.Matches[0].Lexeme.Senses).Translations).TranslationText);
        Assert.Equal(new[] { "query_resolution", "sense_inventory", "translation_completion" }, rig.Stages.Calls);
        await using var db = database.Open();
        Assert.True(await db.WordLexemes.AnyAsync(item => item.Id == response.Matches[0].Lexeme.Id));
        Assert.Equal(3, await db.DictionaryAiWorkItems.CountAsync());
        Assert.All(await db.DictionaryAiWorkItems.ToArrayAsync(), item =>
        {
            Assert.Equal(DictionaryAiWorkStatus.Succeeded, item.Status);
            Assert.Equal(1, item.AttemptCount);
            Assert.NotNull(item.ProviderSourceId);
            Assert.Null(item.LeaseToken);
        });
        Assert.All(await db.DictionarySources.ToArrayAsync(), item => Assert.Equal(DictionarySourceKind.Generated, item.Kind));
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item =>
            Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, item.ReviewStatus));
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.UserMeanings.CountAsync());
        Assert.Equal(0, await db.Collections.CountAsync());
        Assert.Equal(0, await db.CollectionItems.CountAsync());
        Assert.Equal(0, await db.ExampleSentences.CountAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("gehen", "de", "headword")]
    [InlineData("geht", "de", "inflected_form")]
    [InlineData("going", "en", "reference_translation")]
    public async Task Cold_resolution_preserves_query_direction_and_reuses_the_persisted_match(string text, string language, string type)
    {
        var database = await CreateAsync();
        using var rig = database.Rig();
        var request = new DictionaryResolutionRequest(text, language, "de", "en");
        var first = await rig.Service.ResolveAsync(request);
        Assert.Equal("resolved", first.Status);
        Assert.Equal(type, Assert.Single(first.Matches).MatchType);
        var calls = rig.Stages.Calls.Count;
        var second = await rig.Service.ResolveAsync(request);
        Assert.Equal(first.Matches[0].Lexeme.Id, Assert.Single(second.Matches).Lexeme.Id);
        Assert.Equal(calls, rig.Stages.Calls.Count);
        if (language == "en")
        {
            await using var db = database.Open();
            var english = await db.Languages.SingleAsync(item => item.Code == "en");
            Assert.Empty(await db.WordSenses.Where(item => item.WordLexeme.Word.LanguageId == english.Id).ToArrayAsync());
        }
    }

    [DictionaryPostgresFact]
    public async Task Existing_usable_hit_and_disabled_miss_make_zero_provider_calls()
    {
        var database = await CreateAsync();
        using (var disabled = database.Rig(false))
        {
            Assert.Equal("not_found", (await disabled.Service.ResolveAsync(Request)).Status);
            Assert.Empty(disabled.Stages.Calls);
        }

        await database.SeedAsync();
        using var hit = database.Rig();
        Assert.Equal("resolved", (await hit.Service.ResolveAsync(Request)).Status);
        Assert.Empty(hit.Stages.Calls);
        await using var db = database.Open();
        Assert.Equal(0, await db.DictionaryAiWorkItems.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task Existing_senses_skip_query_and_inventory_and_complete_only_missing_translations()
    {
        var database = await CreateAsync();
        await database.SeedAsync(translations: false);
        using var rig = database.Rig();
        Assert.Equal("resolved", (await rig.Service.ResolveAsync(Request)).Status);
        Assert.Equal(new[] { "translation_completion" }, rig.Stages.Calls);
        await using var db = database.Open();
        Assert.Equal(1, await db.WordSenses.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task Ten_competing_requests_share_one_claim_owner_and_one_generation_per_core_stage()
    {
        var database = await CreateAsync();
        var rigs = Enumerable.Range(0, 10).Select(_ => database.Rig()).ToArray();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rigs[0].Stages.BeforeQuery = async () =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
        };
        try
        {
            var first = rigs[0].Service.ResolveAsync(Request);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var others = rigs.Skip(1).Select(rig => rig.Service.ResolveAsync(Request)).ToArray();
            await Task.Delay(200);
            Assert.Equal(1, rigs.Sum(rig => rig.Stages.Calls.Count));
            release.TrySetResult();
            var results = await Task.WhenAll(new[] { first }.Concat(others));
            Assert.All(results, result => Assert.Equal("resolved", result.Status));
            Assert.Single(results.Select(result => result.Matches[0].Lexeme.Id).Distinct());
            Assert.Equal(3, rigs.Sum(rig => rig.Stages.Calls.Count));
            await using var db = database.Open();
            Assert.Equal(1, await db.WordSenses.CountAsync());
            Assert.Equal(1, await db.SenseTranslations.CountAsync());
        }
        finally
        {
            release.TrySetResult();
            foreach (var rig in rigs)
            {
                rig.Dispose();
            }
        }
    }

    [DictionaryPostgresFact]
    public async Task Optional_enrichment_is_explicit_and_keeps_partial_grammar_distinct_from_completeness()
    {
        var database = await CreateAsync();
        await database.SeedAsync();
        using var rig = database.Rig();
        await rig.Service.ResolveAsync(Request);
        Assert.Empty(rig.Stages.Calls);
        await rig.Coordinator.EnrichAsync(Request);
        Assert.Equal(new[] { "grammar_morphology", "lexical_relations", "pronunciation" }, rig.Stages.Calls);
        await using var db = database.Open();
        var states = await db.DictionaryComponentStates.ToArrayAsync();
        Assert.Equal(DictionaryComponentCoverageStatus.Partial,
            states.Single(item => item.ComponentType == DictionaryComponentType.GrammarMorphology).CoverageStatus);
        Assert.Equal(DictionaryComponentCoverageStatus.Complete,
            states.Single(item => item.ComponentType == DictionaryComponentType.LexicalRelations).CoverageStatus);
        Assert.Equal(DictionaryComponentCoverageStatus.Complete,
            states.Single(item => item.ComponentType == DictionaryComponentType.Pronunciations).CoverageStatus);
        Assert.All(states, item => Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, item.ReviewStatus));
        Assert.Equal(1, await db.WordForms.CountAsync());
        Assert.Equal(1, await db.Pronunciations.CountAsync());
        Assert.Equal(1, await db.LexicalRelations.CountAsync());
        var before = rig.Stages.Calls.Count;
        await rig.Service.ResolveAsync(Request);
        Assert.Equal(before, rig.Stages.Calls.Count);
        await rig.Coordinator.EnrichAsync(Request);
        Assert.Equal(before + 1, rig.Stages.Calls.Count);
        Assert.Equal(1, await db.WordGrammarProfiles.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task Expired_claim_is_reclaimed_and_the_old_token_cannot_call_or_commit()
    {
        var database = await CreateAsync();
        await database.SeedAsync(senses: false);
        using var old = database.Rig();
        var work = await old.Store.AcquireAsync(Request, Candidate, "sense_inventory", database.Clock.UtcNow.AddSeconds(180), default);
        var result = await RunAsync(old, work!);
        database.Clock.UtcNow = database.Clock.UtcNow.AddSeconds(121);
        using var winner = database.Rig();
        var replacement = await winner.Store.AcquireAsync(Request, Candidate, "sense_inventory", database.Clock.UtcNow.AddSeconds(60), default);
        Assert.NotNull(replacement);
        Assert.NotEqual(work!.Permit.LeaseToken, replacement.Permit.LeaseToken);
        Assert.Null(await old.Store.GetPermitAsync(work.Scope));
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => old.Store.CommitAsync(work, result, default));
        Assert.Equal("work_not_owned", failure.ReasonCode);
        var winningResult = await RunAsync(winner, replacement);
        await winner.Store.CommitAsync(replacement, winningResult, default);
        await winner.Store.FinishAsync(replacement, null, default);
        await using var db = database.Open();
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal(1, await db.DictionaryAiWorkItems.CountAsync(item => item.Status == DictionaryAiWorkStatus.Cancelled));
    }

    [DictionaryPostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Revision_or_lease_token_change_rejects_the_obsolete_candidate(bool changeRevision)
    {
        var database = await CreateAsync();
        await database.SeedAsync(senses: false);
        using var rig = database.Rig();
        var work = (await rig.Store.AcquireAsync(Request, Candidate, "sense_inventory", database.Clock.UtcNow.AddSeconds(60), default))!;
        var result = await RunAsync(rig, work);
        await using (var changed = database.Open())
        {
            if (changeRevision)
            {
                await changed.DictionaryComponentStates.ExecuteUpdateAsync(set =>
                    set.SetProperty(item => item.ContentRevision, item => item.ContentRevision + 1));
            }
            else
            {
                await changed.DictionaryAiWorkItems.ExecuteUpdateAsync(set => set.SetProperty(item => item.LeaseToken, Guid.NewGuid()));
            }
        }

        Assert.Null(await rig.Store.GetPermitAsync(work.Scope));
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Store.CommitAsync(work, result, default));
        await using var db = database.Open();
        Assert.Equal(0, await db.WordSenses.CountAsync());
        Assert.Equal(0, await db.DictionarySources.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task Canonical_winner_is_reread_instead_of_inserting_a_duplicate_translation()
    {
        var database = await CreateAsync();
        await database.SeedAsync(translations: false);
        using var rig = database.Rig();
        rig.Stages.BeforeTranslation = async () =>
        {
            await using var winner = database.Open();
            var sense = await winner.WordSenses.SingleAsync();
            var language = await winner.Languages.SingleAsync(item => item.Code == "en");
            winner.SenseTranslations.Add(sense.AddTranslation(language.Id, "go"));
            await winner.SaveChangesAsync();
        };
        var response = await rig.Service.ResolveAsync(Request);
        Assert.Equal("resolved", response.Status);
        Assert.Equal("go", response.Matches[0].Lexeme.Senses[0].Translations[0].TranslationText);
        await using var db = database.Open();
        Assert.Equal(1, await db.SenseTranslations.CountAsync());
        Assert.Equal(0, await db.DictionarySources.CountAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("query_resolution", "words")]
    [InlineData("query_resolution", "word_lexemes")]
    [InlineData("query_resolution", "dictionary_sources")]
    [InlineData("sense_inventory", "word_senses")]
    [InlineData("translation_completion", "sense_translations")]
    [InlineData("translation_completion", "word_lexemes")]
    [InlineData("grammar_morphology", "word_forms")]
    [InlineData("grammar_morphology", "word_grammar_profiles")]
    [InlineData("lexical_relations", "lexical_relations")]
    [InlineData("pronunciation", "pronunciations")]
    public async Task Failure_after_each_owned_write_group_rolls_back_the_entire_stage(string stage, string table)
    {
        var database = await CreateAsync();
        if (stage != "query_resolution")
        {
            await database.SeedAsync(senses: stage != "sense_inventory", translations: false);
        }

        using var rig = database.Rig();
        var work = (await rig.Store.AcquireAsync(Request, stage == "query_resolution" ? null : Candidate,
            stage, database.Clock.UtcNow.AddSeconds(60), default))!;
        var result = await RunAsync(rig, work);
        await using var before = database.Open();
        var counts = await CountsAsync(before);
        database.Fault.FailAfterTable = table;
        await Assert.ThrowsAnyAsync<Exception>(() => rig.Store.CommitAsync(work, result, default));
        await rig.Store.FinishAsync(work, "injected_failure", default);
        await using var after = database.Open();
        Assert.Equal(counts, await CountsAsync(after));
        Assert.All(await after.DictionaryComponentStates.ToArrayAsync(), item =>
        {
            Assert.Equal(DictionaryComponentCoverageStatus.Missing, item.CoverageStatus);
            Assert.Equal(1, item.ContentRevision);
        });
        Assert.Equal(DictionaryAiWorkStatus.Failed, (await after.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresFact]
    public async Task Corrections_block_all_additions_and_preserve_existing_rows_and_component_revisions()
    {
        var database = await CreateAsync();
        await database.SeedAsync();
        await using (var seed = database.Open())
        {
            var lexeme = await seed.WordLexemes.SingleAsync();
            seed.WordSenses.Add(lexeme.AddSense(definitionText: "einen Ort verlassen"));
            await seed.SaveChangesAsync();
        }

        using var rig = database.Rig();
        var work = (await rig.Store.AcquireAsync(Request, Candidate, "translation_completion", database.Clock.UtcNow.AddSeconds(60), default))!;
        var request = (DictionaryAiTranslationCompletionRequest)work.Request;
        var old = request.ExistingData.Senses.Single(item => item.Translations.Count > 0);
        var response = new DictionaryAiTranslationCompletionResult(request.SchemaVersion, request.Stage, "completed",
            new([], request.ExistingData.Senses.Select(item => new DictionaryAiNewTranslation(item.Reference,
                item.Reference == old.Reference ? "walk" : "leave", "en", null, null, null)).ToArray()),
            [new(old.Translations[0].Reference, "translation_mismatch", "walk", "en")], null);
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Store.CommitAsync(work, response, default));
        Assert.Equal("correction_required", failure.ReasonCode);
        await rig.Store.FinishAsync(work, failure.ReasonCode, default);
        await using var db = database.Open();
        Assert.Equal("go", (await db.SenseTranslations.SingleAsync()).TranslationText);
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item => Assert.Equal(1, item.ContentRevision));
        Assert.Equal(0, await db.DictionarySources.CountAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData(DictionaryComponentReviewStatus.NeedsReview)]
    [InlineData(DictionaryComponentReviewStatus.Rejected)]
    public async Task Blocked_components_are_not_automatically_enriched(DictionaryComponentReviewStatus review)
    {
        var database = await CreateAsync();
        await database.SeedAsync();
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            db.DictionaryComponentStates.Add(lexeme.AddComponentState(DictionaryComponentType.GrammarMorphology,
                DictionaryComponentCoverageStatus.Partial, review, "de-verb-v1"));
            await db.SaveChangesAsync();
        }

        using var rig = database.Rig();
        Assert.Equal("resolved", (await rig.Service.ResolveAsync(Request)).Status);
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Coordinator.EnrichAsync(Request));
        Assert.Equal("component_blocked", failure.ReasonCode);
        Assert.Empty(rig.Stages.Calls);
    }


    [DictionaryPostgresTheory]
    [InlineData("query_resolution")]
    [InlineData("sense_inventory")]
    [InlineData("translation_completion")]
    public async Task Core_provider_failure_returns_unavailable_without_failed_stage_rows(string stage)
    {
        var database = await CreateAsync();
        using var rig = database.Rig();
        rig.Stages.FailStage = stage;
        var response = await rig.Service.ResolveAsync(Request);
        Assert.Equal("unavailable", response.Status);
        Assert.Empty(response.Matches);
        await using var db = database.Open();
        Assert.Equal(0, await db.SenseTranslations.CountAsync());
        if (stage != "translation_completion")
        {
            Assert.Equal(0, await db.WordSenses.CountAsync());
        }

        if (stage == "query_resolution")
        {
            Assert.Equal(0, await db.Words.CountAsync());
        }

        Assert.All(await db.DictionaryAiWorkItems.Where(item => item.Status == DictionaryAiWorkStatus.Failed).ToArrayAsync(),
            item => Assert.Equal("provider_unavailable", item.LastFailureCode));
    }

    [DictionaryPostgresFact]
    public async Task Optional_provider_failure_preserves_committed_core_and_prior_independent_stages()
    {
        var database = await CreateAsync();
        await database.SeedAsync();
        using var rig = database.Rig();
        rig.Stages.FailStage = "lexical_relations";
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Coordinator.EnrichAsync(Request));
        Assert.Equal("resolved", (await rig.Service.ResolveAsync(Request)).Status);
        await using var db = database.Open();
        Assert.Equal(1, await db.WordGrammarProfiles.CountAsync());
        Assert.Equal(1, await db.WordForms.CountAsync());
        Assert.Equal(0, await db.LexicalRelations.CountAsync());
    }


    [DictionaryPostgresFact]
    public async Task Caller_cancellation_releases_the_query_claim_without_canonical_writes()
    {
        var database = await CreateAsync();
        using var rig = database.Rig();
        using var cancellation = new CancellationTokenSource();
        rig.Stages.BeforeQuery = () =>
        {
            cancellation.Cancel();
            return Task.CompletedTask;
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Service.ResolveAsync(Request, cancellation.Token));
        await using var db = database.Open();
        Assert.Equal(0, await db.Words.CountAsync());
        Assert.Equal(DictionaryAiWorkStatus.Cancelled, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresTheory]
    [InlineData("dictionary_component_states")]
    [InlineData("dictionary_ai_work_items")]
    [InlineData("word_grammar_profiles")]
    public async Task Failure_after_state_provenance_or_profile_update_rolls_back_content_and_metadata(string table)
    {
        var database = await CreateAsync();
        var grammar = table == "word_grammar_profiles";
        await database.SeedAsync(senses: grammar, translations: grammar);
        if (grammar)
        {
            await using var seed = database.Open();
            var lexeme = await seed.WordLexemes.SingleAsync();
            seed.WordGrammarProfiles.Add(lexeme.AddGrammarProfile("verb"));
            await seed.SaveChangesAsync();
        }

        using var rig = database.Rig();
        var work = (await rig.Store.AcquireAsync(Request, Candidate, grammar ? "grammar_morphology" : "sense_inventory",
            database.Clock.UtcNow.AddSeconds(60), default))!;
        object result = grammar
            ? new DictionaryAiGrammarResult(DictionaryAiGrammarContract.SchemaVersion, "grammar_morphology", "completed",
                new([], ((DictionaryAiGrammarRequest)work.Request).ExistingData.GrammarProfiles.Select(item => item.Reference).ToArray(),
                    [], new([], [new("infinitive", "known", ["gehen"], null)], [], [])), [], null)
            : await RunAsync(rig, work);
        await using var before = database.Open();
        var counts = await CountsAsync(before);
        database.Fault.FailAfterUpdate = table;
        await Assert.ThrowsAnyAsync<Exception>(() => rig.Store.CommitAsync(work, result, default));
        await using var after = database.Open();
        Assert.Equal(counts, await CountsAsync(after));
        Assert.All(await after.DictionaryComponentStates.ToArrayAsync(), state => Assert.Equal(1, state.ContentRevision));
        if (grammar)
        {
            Assert.Null((await after.WordGrammarProfiles.SingleAsync()).FeaturesJson);
        }
    }

    [DictionaryPostgresTheory]
    [InlineData("complete", DictionaryComponentCoverageStatus.Complete)]
    [InlineData("unknown", DictionaryComponentCoverageStatus.Partial)]
    [InlineData("missing_slot", DictionaryComponentCoverageStatus.Partial)]
    [InlineData("not_applicable", DictionaryComponentCoverageStatus.Complete)]
    public async Task Grammar_completeness_requires_the_full_approved_applicable_profile(
        string kind, DictionaryComponentCoverageStatus expected)
    {
        var database = await CreateAsync();
        await database.SeedAsync();
        using var rig = database.Rig();
        var work = (await rig.Store.AcquireAsync(Request, Candidate, "grammar_morphology", database.Clock.UtcNow.AddSeconds(60), default))!;
        var request = (DictionaryAiGrammarRequest)work.Request;
        var features = new DictionaryAiGrammarFeature[]
        {
            new("conjugation_class", "known", ["strong"], null),
            new("separability", "known", ["non_separable"], null),
            new("reflexivity", "known", ["non_reflexive"], null),
            new("auxiliary_selection", "known", ["sein"], null),
            new("verb_kind", "known", ["lexical"], null)
        };
        if (kind == "unknown")
        {
            features[0] = new("conjugation_class", "unknown", [], null);
        }

        var slots = new List<DictionaryAiActiveParadigmSlot>();
        var moods = new Dictionary<string, string[]>
        {
            ["indicative"] = ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"],
            ["subjunctive_i"] = ["present", "perfect", "future_i", "future_ii"],
            ["subjunctive_ii"] = ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"]
        };
        foreach (var mood in moods)
        foreach (var tense in mood.Value)
        foreach (var person in new[] { "first", "second", "third" })
        foreach (var number in new[] { "singular", "plural" })
        {
            slots.Add(new(mood.Key, tense, person, number, kind == "not_applicable" ? "not_applicable" : "known",
                kind == "not_applicable" ? [] : ["gehen"], kind == "not_applicable" ? "Explicit applicability fixture." : null));
        }

        slots.Add(new("imperative", "present", "second", "singular", "known", ["geh"], null));
        slots.Add(new("imperative", "present", "second", "plural", "known", ["geht"], null));
        slots.Add(new("imperative", "present", "formal", null, "known", ["gehen Sie"], null));
        if (kind == "missing_slot")
        {
            slots.RemoveAt(0);
        }

        var principal = new DictionaryAiGrammarFeature[]
        {
            new("infinitive", "known", ["gehen"], null), new("present_3sg", "known", ["geht"], null),
            new("preterite", "known", ["ging"], null), new("past_participle", "known", ["gegangen"], null),
            new("auxiliary", "known", ["sein"], null)
        };
        var response = new DictionaryAiGrammarResult(request.SchemaVersion, request.Stage, "completed",
            new([], [], [], new(features, principal, slots, request.ExistingData.Lexeme.Senses.Select(sense =>
                new DictionaryAiSenseValency(sense.Reference, "known", "intransitive", ["sein"], [], null)).ToArray())), [], null);
        await rig.Store.CommitAsync(work, response, default);
        await using var db = database.Open();
        var state = await db.DictionaryComponentStates.SingleAsync(item => item.ComponentType == DictionaryComponentType.GrammarMorphology);
        Assert.Equal(expected, state.CoverageStatus);
        Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, state.ReviewStatus);
    }


    [DictionaryPostgresFact]
    public async Task Foreign_definition_language_is_not_silently_relabeled_as_English()
    {
        var database = await CreateAsync();
        await database.SeedAsync(translations: false);
        await using (var seed = database.Open())
        {
            var foreign = new LexiLoop.Domain.Models.Languages.Language("fr", "French");
            seed.Languages.Add(foreign);
            await seed.SaveChangesAsync();
            await seed.WordSenses.ExecuteUpdateAsync(set => set.SetProperty(item => item.DefinitionLanguageId, foreign.Id));
        }

        using var rig = database.Rig();
        Assert.Equal("unavailable", (await rig.Service.ResolveAsync(Request)).Status);
        Assert.Empty(rig.Stages.Calls);
        await using var db = database.Open();
        Assert.Equal(0, await db.SenseTranslations.CountAsync());
    }

    private static async Task<object> RunAsync(RuntimeRig rig, DictionaryAiStageWork work) => work.Request switch
    {
        DictionaryAiQueryResolutionRequest request => await rig.Stages.ResolveAsync(request),
        DictionaryAiSenseInventoryRequest request => await rig.Stages.ReviewAsync(request),
        DictionaryAiTranslationCompletionRequest request => await rig.Stages.CompleteAsync(request),
        DictionaryAiGrammarRequest request => await rig.Stages.EnrichAsync(request),
        DictionaryAiLexicalRelationsRequest request => await rig.Stages.EnrichAsync(request),
        DictionaryAiPronunciationRequest request => await rig.Stages.EnrichAsync(request),
        _ => throw new InvalidOperationException()
    };

    private static async Task<int[]> CountsAsync(LexiLoop.Infrastructure.Persistence.LexiLoopDbContext db) =>
        [await db.Words.CountAsync(), await db.WordLexemes.CountAsync(), await db.WordSenses.CountAsync(),
            await db.SenseTranslations.CountAsync(), await db.WordForms.CountAsync(), await db.WordGrammarProfiles.CountAsync(),
            await db.LexicalRelations.CountAsync(), await db.Pronunciations.CountAsync(), await db.DictionarySources.CountAsync()];
}
