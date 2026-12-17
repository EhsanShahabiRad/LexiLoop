using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryIdentityFlowHttpTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static DictionaryAiLexicalIdentity Identity(bool separable) =>
        new(DictionaryAiLexicalIdentity.Profile, separable ? "separable_prefix_stress" : "inseparable_stem_stress");
    private static DictionaryResolutionRequest Request => new("umfahren", "de", "de", "en");

    [VerbFlowPostgresTheory]
    [InlineData("umfahren")]
    [InlineData("übersetzen")]
    public async Task Cold_HTTP_flow_commits_distinct_variants_and_reuses_the_committed_owners(string lemma)
    {
        var database = await CreateAsync();
        var state = new State { Lemma = lemma };
        await using var host = await Host.StartAsync(database, state);
        var first = await host.ResolveAsync(new(lemma, "de", "de", "en"));
        Assert.Equal(2, first.Matches.Count);
        Assert.Equal(2, first.Matches.Select(item => item.Lexeme.Id).Distinct().Count());
        Assert.Equal(9, state.Generations.Count);
        var calls = state.Generations.Count;
        var second = await host.ResolveAsync(new(lemma, "de", "de", "en"));
        Assert.Equal(first.Matches.Select(item => item.Lexeme.Id), second.Matches.Select(item => item.Lexeme.Id));
        Assert.Equal(calls, state.Generations.Count);
        await using var db = database.Open();
        Assert.Equal(1, await db.Words.CountAsync());
        var owners = await db.WordLexemes.Include(item => item.Senses).ToArrayAsync();
        Assert.Equal(2, owners.Length);
        Assert.All(owners, owner => { Assert.StartsWith("ai2:", owner.LexemeKey); Assert.Single(owner.Senses); });
        Assert.Equal(2, owners.Select(item => item.LexemeKey).Distinct().Count());
        Assert.All(await db.DictionaryAiWorkItems.ToArrayAsync(), item => Assert.EndsWith("-v2", item.SchemaVersion));
        Assert.All(await db.DictionarySources.ToArrayAsync(), item => Assert.Contains("prompt-v2", item.Version));
        Assert.Equal(0, await db.UserMeanings.CountAsync());
        Assert.Equal(0, await db.Collections.CountAsync());
        Assert.Equal(0, await db.Users.CountAsync());
    }

    [VerbFlowPostgresTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Preloaded_or_mixed_variants_reuse_imported_IDs_and_do_not_rekey(int preloaded)
    {
        var database = await CreateAsync();
        var ids = await SeedAsync(database, preloaded, translated: false);
        var before = await KeysAsync(database);
        var state = new State();
        await using var host = await Host.StartAsync(database, state);
        var result = await host.ResolveAsync(Request);
        Assert.Equal(2, result.Matches.Count);
        Assert.All(ids, id => Assert.Contains(result.Matches, item => item.Lexeme.Id == id));
        var after = await KeysAsync(database);
        Assert.All(before, item => Assert.Equal(item.Value, after[item.Key]));
        Assert.Contains(state.Generations, item => item.StartsWith("query_resolution", StringComparison.Ordinal));
        Assert.Equal(2, after.Count);
    }

    [VerbFlowPostgresTheory]
    [InlineData("form")]
    [InlineData("reverse")]
    public async Task Aliases_do_not_expand_one_matched_variant_into_its_sibling(string alias)
    {
        var database = await CreateAsync();
        var ids = await SeedAsync(database, 2, translated: true);
        await using (var db = database.Open())
        {
            var owner = await db.WordLexemes.SingleAsync(item => item.Id == ids[0]);
            db.WordForms.Add(owner.AddForm("present_3sg", "fährt"));
            await db.SaveChangesAsync();
        }
        var state = new State();
        await using var host = await Host.StartAsync(database, state);
        var result = await host.ResolveAsync(alias == "form" ? new("fährt", "de", "de", "en")
            : new("knock over", "en", "de", "en"));
        Assert.Equal(ids[0], Assert.Single(result.Matches).Lexeme.Id);
        Assert.Empty(state.Generations);
        await using var scope = host.App.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IDictionaryAiIdentityRuntimeStore>();
        var discovered = await store.DiscoverIdentityAsync(alias == "form" ? new("fährt", "de", "de", "en")
            : new("knock over", "en", "de", "en"), CancellationToken.None);
        Assert.Equal(ids[0], store.IdentityOwnerId(Assert.Single(discovered)));
    }

    [VerbFlowPostgresTheory]
    [InlineData("forged_reference")]
    [InlineData("v1_response")]
    public async Task Forged_or_old_version_provider_results_do_not_create_canonical_rows(string failure)
    {
        var database = await CreateAsync();
        var state = new State { Failure = failure };
        await using var host = await Host.StartAsync(database, state);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", Request);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await using var db = database.Open();
        Assert.Equal(0, await db.WordLexemes.CountAsync());
        Assert.Equal(0, await db.DictionarySources.CountAsync());
    }

    [VerbFlowPostgresTheory]
    [InlineData("words")]
    [InlineData("word_lexemes")]
    [InlineData("dictionary_component_states")]
    public async Task Failed_identity_write_group_rolls_back_both_variants(string table)
    {
        var database = await CreateAsync();
        database.Fault.FailAfterTable = table;
        await using var host = await Host.StartAsync(database, new());
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", Request);
        Assert.False(response.IsSuccessStatusCode);
        await using var db = database.Open();
        Assert.Equal(0, await db.Words.CountAsync());
        Assert.Equal(0, await db.WordLexemes.CountAsync());
        Assert.Equal(0, await db.DictionarySources.CountAsync());
        Assert.Equal(0, await db.DictionaryComponentStates.CountAsync());
    }

    [VerbFlowPostgresFact]
    public async Task Unknown_legacy_identity_returns_usable_data_but_cannot_be_falsely_assessed()
    {
        var database = await CreateAsync();
        await SeedAsync(database, 1, translated: true, typed: false);
        var state = new State();
        await using var host = await Host.StartAsync(database, state, assessment: true);
        Assert.Single((await host.ResolveAsync(Request)).Matches);
        await using var db = database.Open();
        Assert.Equal(0, await db.DictionaryAiWorkItems.CountAsync());
        Assert.Empty(state.Generations);
        Assert.Null((await db.WordLexemes.SingleAsync()).FeaturesJson);
    }

    [VerbFlowPostgresFact]
    public async Task Ten_competing_HTTP_requests_share_query_and_each_variant_stage()
    {
        var database = await CreateAsync();
        var state = new State { BlockQuery = true };
        await using var host = await Host.StartAsync(database, state);
        var first = host.ResolveAsync(Request);
        await state.QueryEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var others = Enumerable.Range(0, 9).Select(_ => host.ResolveAsync(Request)).ToArray();
        await Task.Delay(150);
        Assert.Single(state.Generations);
        state.QueryRelease.TrySetResult();
        var results = await Task.WhenAll(new[] { first }.Concat(others));
        Assert.All(results, result => Assert.Equal(2, result.Matches.Count));
        Assert.Equal(9, state.Generations.Count);
        await using var db = database.Open();
        Assert.Equal(2, await db.WordLexemes.CountAsync());
        Assert.Equal(2, await db.SenseTranslations.CountAsync());
    }

    [VerbFlowPostgresFact]
    public async Task Assessment_is_nonblocking_and_freshness_is_per_variant_not_per_spelling()
    {
        var database = await CreateAsync();
        await SeedAsync(database, 2, translated: true);
        var state = new State { BlockCoverage = true };
        await using var host = await Host.StartAsync(database, state, assessment: true);
        Assert.Equal(2, (await host.ResolveAsync(Request)).Matches.Count);
        await state.CoverageEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, (await host.ResolveAsync(Request)).Matches.Count);
        state.CoverageRelease.TrySetResult();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            await using var check = database.Open();
            if (await check.DictionaryAiWorkItems.CountAsync(item => item.SchemaVersion == DictionaryAiIdentityContract.CoverageSchema
                && item.Status == DictionaryAiWorkStatus.Succeeded, timeout.Token) == 2) break;
            await Task.Delay(25, timeout.Token);
        }
        var count = state.Generations.Count;
        Assert.Equal(2, (await host.ResolveAsync(Request)).Matches.Count);
        Assert.Equal(count, state.Generations.Count);
        await using var db = database.Open();
        var states = await db.DictionaryComponentStates.ToArrayAsync();
        Assert.Equal(4, states.Length);
        Assert.All(states, item =>
        {
            Assert.Equal(DictionaryComponentReviewStatus.AiReviewed, item.ReviewStatus);
            Assert.Equal(item.ContentRevision, item.ReviewedRevision);
            Assert.Equal(database.Clock.UtcNow.AddMonths(6), item.NextReviewAtUtc);
        });
        Assert.Equal(2, states.Select(item => item.WordLexemeId).Distinct().Count());
    }

    [VerbFlowPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Claims_coordinate_v1_and_v2_for_the_same_owner(bool identityFirst)
    {
        var database = await CreateAsync();
        await SeedAsync(database, 1, translated: false);
        var legacy = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var identities = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var candidate = Assert.Single(await identities.DiscoverIdentityAsync(Request, CancellationToken.None));
        var legacyCandidate = new DictionaryAiQueryResolutionCandidate("umfahren", "verb", "word", "headword", "umfahren");
        var deadline = database.Clock.UtcNow.AddSeconds(60);
        var first = identityFirst
            ? await identities.AcquireIdentityAsync(Request, candidate, "translation_completion", deadline, CancellationToken.None)
            : await legacy.AcquireAsync(Request, legacyCandidate, "translation_completion", deadline, CancellationToken.None);
        Assert.NotNull(first);
        var other = identityFirst
            ? await legacy.AcquireAsync(Request, legacyCandidate, "translation_completion", deadline, CancellationToken.None)
            : await identities.AcquireIdentityAsync(Request, candidate, "translation_completion", deadline, CancellationToken.None);
        Assert.Null(other);
        await (identityFirst ? identities : legacy).FinishAsync(first, "cancelled", CancellationToken.None);
    }

    [VerbFlowPostgresFact]
    public async Task Different_variants_have_independent_claims_and_component_owners()
    {
        var database = await CreateAsync();
        await SeedAsync(database, 2, translated: false);
        var firstStore = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var secondStore = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var firstCandidates = await firstStore.DiscoverIdentityAsync(Request, CancellationToken.None);
        var secondCandidates = await secondStore.DiscoverIdentityAsync(Request, CancellationToken.None);
        var first = await firstStore.AcquireIdentityAsync(Request, firstCandidates[0], "translation_completion",
            database.Clock.UtcNow.AddSeconds(60), CancellationToken.None);
        var second = await secondStore.AcquireIdentityAsync(Request, secondCandidates[1], "translation_completion",
            database.Clock.UtcNow.AddSeconds(60), CancellationToken.None);
        Assert.NotNull(first); Assert.NotNull(second);
        Assert.NotEqual(first.LexemeId, second.LexemeId);
        await firstStore.FinishAsync(first, "cancelled", CancellationToken.None);
        await secondStore.FinishAsync(second, "cancelled", CancellationToken.None);
    }

    [VerbFlowPostgresTheory]
    [InlineData("identity")]
    [InlineData("sibling")]
    [InlineData("lease")]
    public async Task Stale_identity_sibling_or_lease_rejects_dispatch_and_commit(string change)
    {
        var database = await CreateAsync();
        await SeedAsync(database, 1, translated: false);
        var store = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var candidate = Assert.Single(await store.DiscoverIdentityAsync(Request, CancellationToken.None));
        var work = (await store.AcquireIdentityAsync(Request, candidate, "translation_completion",
            database.Clock.UtcNow.AddSeconds(60), CancellationToken.None))!;
        await using (var db = database.Open())
        {
            if (change == "identity")
                await db.WordLexemes.ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson,
                    JsonSerializer.Serialize(new { lexiloopIdentity = Identity(false) }, Json)));
            else if (change == "sibling")
            {
                var word = await db.Words.SingleAsync();
                var verb = await db.PartsOfSpeech.SingleAsync(item => item.Code == "verb");
                word.AddLexeme(verb.Id, lexemeKey: "new_sibling",
                    featuresJson: JsonSerializer.Serialize(new { lexiloopIdentity = Identity(false) }, Json));
                await db.SaveChangesAsync();
            }
            else
                await db.DictionaryAiWorkItems.ExecuteUpdateAsync(set =>
                    set.SetProperty(item => item.LeaseExpiresAtUtc, database.Clock.UtcNow.AddSeconds(-1)));
        }
        Assert.Null(await store.GetPermitAsync(work.Scope));
        var request = (DictionaryAiIdentityStageRequest)work.Request;
        var legacy = (DictionaryAiTranslationCompletionRequest)request.LegacyRequest;
        var result = new DictionaryAiTranslationCompletionResult(request.SchemaVersion, request.Stage, "completed",
            new([], [new(legacy.ExistingData.Senses[0].Reference, "knock over", "en", null, null, null)]), [], null);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => store.CommitAsync(work, result, CancellationToken.None));
        await using var current = database.Open();
        Assert.Equal(0, await current.SenseTranslations.CountAsync());
    }

    [VerbFlowPostgresFact]
    public async Task Optional_stages_keep_forms_grammar_and_IPA_on_the_selected_variant()
    {
        var database = await CreateAsync();
        var ids = await SeedAsync(database, 2, translated: true);
        await using (var db = database.Open())
        {
            var owner = await db.WordLexemes.SingleAsync(item => item.Id == ids[0]);
            db.WordForms.Add(owner.AddForm("present", "fährt"));
            await db.SaveChangesAsync();
        }
        var state = new State();
        await using var host = await Host.StartAsync(database, state);
        await using (var scope = host.App.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IDictionaryAiEnrichmentService>()
                .EnrichAsync(new("fährt", "de", "de", "en"));
        await using var check = database.Open();
        Assert.Single(await check.WordGrammarProfiles.Where(item => item.WordLexemeId == ids[0]).ToArrayAsync());
        Assert.Single(await check.Pronunciations.Where(item => item.WordLexemeId == ids[0]).ToArrayAsync());
        Assert.Empty(await check.WordGrammarProfiles.Where(item => item.WordLexemeId == ids[1]).ToArrayAsync());
        Assert.Empty(await check.Pronunciations.Where(item => item.WordLexemeId == ids[1]).ToArrayAsync());
        Assert.Equal(3, state.Generations.Count);
    }

    [VerbFlowPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cold_query_claims_coordinate_across_schema_versions(bool identityFirst)
    {
        var database = await CreateAsync();
        var legacy = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var identities = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var deadline = database.Clock.UtcNow.AddSeconds(60);
        var first = identityFirst
            ? await identities.AcquireIdentityAsync(Request, null, "query_resolution", deadline, CancellationToken.None)
            : await legacy.AcquireAsync(Request, null, "query_resolution", deadline, CancellationToken.None);
        Assert.NotNull(first);
        var other = identityFirst
            ? await legacy.AcquireAsync(Request, null, "query_resolution", deadline, CancellationToken.None)
            : await identities.AcquireIdentityAsync(Request, null, "query_resolution", deadline, CancellationToken.None);
        Assert.Null(other);
        await (identityFirst ? identities : legacy).FinishAsync(first, "cancelled", CancellationToken.None);
    }

    [VerbFlowPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Known_owner_query_and_legacy_component_cannot_overlap(bool queryFirst)
    {
        var database = await CreateAsync();
        await SeedAsync(database, 1, translated: false);
        var legacy = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var identities = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var candidate = new DictionaryAiQueryResolutionCandidate("umfahren", "verb", "word", "headword", "umfahren");
        var deadline = database.Clock.UtcNow.AddSeconds(60);
        var first = queryFirst
            ? await identities.AcquireIdentityAsync(Request, null, "query_resolution", deadline, CancellationToken.None)
            : await legacy.AcquireAsync(Request, candidate, "translation_completion", deadline, CancellationToken.None);
        Assert.NotNull(first);
        var other = queryFirst
            ? await legacy.AcquireAsync(Request, candidate, "translation_completion", deadline, CancellationToken.None)
            : await identities.AcquireIdentityAsync(Request, null, "query_resolution", deadline, CancellationToken.None);
        Assert.Null(other);
        await (queryFirst ? identities : legacy).FinishAsync(first, "cancelled", CancellationToken.None);
    }

    [VerbFlowPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Identity_query_and_coverage_assessment_cannot_claim_the_same_owner(bool queryFirst)
    {
        var database = await CreateAsync();
        var ids = await SeedAsync(database, 1, translated: true);
        var queryStore = new EfDictionaryAiRuntimeStore(database.Options, database.Clock);
        var coverage = new EfDictionaryAiRuntimeStore(database.Options, database.Clock,
            new DictionaryCoreCoveragePolicy(true, ProtocolVersion: "v2"));
        DictionaryAiStageWork? query;
        if (queryFirst)
        {
            query = await queryStore.AcquireIdentityAsync(Request, null, "query_resolution",
                database.Clock.UtcNow.AddSeconds(60), CancellationToken.None);
            Assert.NotNull(query);
            await coverage.EnqueueAsync(ids, CancellationToken.None);
            Assert.Null(await coverage.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(60), CancellationToken.None));
        }
        else
        {
            await coverage.EnqueueAsync(ids, CancellationToken.None);
            query = await queryStore.AcquireIdentityAsync(Request, null, "query_resolution",
                database.Clock.UtcNow.AddSeconds(60), CancellationToken.None);
            Assert.Null(query);
        }
        await using var db = database.Open();
        Assert.Equal(queryFirst ? 0 : 1, await db.DictionaryAiWorkItems.CountAsync(
            item => item.SchemaVersion == DictionaryAiIdentityContract.CoverageSchema));
        if (query is not null) await queryStore.FinishAsync(query, "cancelled", CancellationToken.None);
    }

    [VerbFlowPostgresTheory]
    [InlineData("unknown")]
    [InlineData("contradictory_grammar")]
    [InlineData("same_code")]
    public async Task Unresolved_legacy_evidence_is_not_coerced_into_a_generated_variant(string evidence)
    {
        var database = await CreateAsync();
        await SeedAsync(database, evidence == "same_code" ? 2 : 1, translated: false, typed: evidence != "unknown");
        await using (var db = database.Open())
        {
            if (evidence == "same_code")
                await db.WordLexemes.ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson,
                    JsonSerializer.Serialize(new { lexiloopIdentity = Identity(true) }, Json)));
            if (evidence == "contradictory_grammar")
            {
                var owner = await db.WordLexemes.SingleAsync();
                owner.AddGrammarProfile("verb", isSeparable: false);
                await db.SaveChangesAsync();
            }
        }
        var before = await KeysAsync(database);
        var state = new State();
        await using var host = await Host.StartAsync(database, state);
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", Request);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(before, await KeysAsync(database));
        await using var current = database.Open();
        Assert.Equal(0, await current.SenseTranslations.CountAsync());
        Assert.Equal(0, await current.DictionarySources.CountAsync());
        if (evidence != "same_code") Assert.Empty(state.Generations);
    }

    [VerbFlowPostgresFact]
    public async Task Ambiguous_English_target_keeps_word_only_link_without_merging_or_adding_forms()
    {
        var database = await CreateAsync();
        Guid target;
        await using (var db = database.Open())
        {
            var english = await db.Languages.SingleAsync(item => item.Code == "en");
            var verb = await db.PartsOfSpeech.SingleAsync(item => item.Code == "verb");
            var word = new Word("drive", english.Id);
            word.AddLexeme(verb.Id, lexemeKey: "english_first");
            word.AddLexeme(verb.Id, lexemeKey: "english_second");
            target = word.Id;
            db.Words.Add(word);
            await db.SaveChangesAsync();
        }
        await using var host = await Host.StartAsync(database, new() { TargetLookup = true });
        Assert.Equal(2, (await host.ResolveAsync(Request)).Matches.Count);
        await using var current = database.Open();
        Assert.Equal(2, await current.WordLexemes.CountAsync(item => item.WordId == target));
        Assert.All(await current.SenseTranslations.ToArrayAsync(), item =>
        {
            Assert.Equal(target, item.TargetWordId);
            Assert.Null(item.TargetWordLexemeId);
        });
        Assert.Empty(await current.WordForms.ToArrayAsync());
    }

    [VerbFlowPostgresFact]
    public async Task Translation_write_failure_keeps_prior_independent_stages_but_no_partial_lookup_or_review()
    {
        var database = await CreateAsync();
        database.Fault.FailAfterTable = "sense_translations";
        await using var host = await Host.StartAsync(database, new() { TargetLookup = true });
        using var response = await host.Client.PostAsJsonAsync("/api/dictionary/resolve", Request);
        Assert.False(response.IsSuccessStatusCode);
        await using var db = database.Open();
        Assert.Equal(2, await db.WordLexemes.CountAsync());
        Assert.Equal(1, await db.Words.CountAsync());
        Assert.Equal(0, await db.SenseTranslations.CountAsync());
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item =>
            Assert.Null(item.ReviewedRevision));
    }

    [VerbFlowPostgresFact]
    public async Task A_new_worker_scope_resumes_only_the_durable_v2_assessment()
    {
        var database = await CreateAsync();
        var ids = await SeedAsync(database, 1, translated: true);
        var store = new EfDictionaryAiRuntimeStore(database.Options, database.Clock,
            new DictionaryCoreCoveragePolicy(true, ProtocolVersion: "v2"));
        await store.EnqueueAsync(ids, CancellationToken.None);
        await using var host = await Host.StartAsync(database, new(), assessment: true);
        await WaitAssessmentAsync(database, DictionaryAiWorkStatus.Succeeded);
        await using var db = database.Open();
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), item =>
            Assert.Equal(database.Clock.UtcNow.AddMonths(6), item.NextReviewAtUtc));
    }

    [VerbFlowPostgresFact]
    public async Task Identity_change_while_assessment_is_in_flight_does_not_advance_review()
    {
        var database = await CreateAsync();
        await SeedAsync(database, 1, translated: true);
        var state = new State { BlockCoverage = true };
        await using var host = await Host.StartAsync(database, state, assessment: true);
        Assert.Single((await host.ResolveAsync(Request)).Matches);
        await state.CoverageEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await using (var db = database.Open())
            await db.WordLexemes.ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson,
                JsonSerializer.Serialize(new { lexiloopIdentity = Identity(false) }, Json)));
        state.CoverageRelease.TrySetResult();
        await WaitAssessmentAsync(database, DictionaryAiWorkStatus.Failed);
        await using var current = database.Open();
        Assert.All(await current.DictionaryComponentStates.ToArrayAsync(), item =>
        {
            Assert.Null(item.ReviewedRevision);
            Assert.Null(item.NextReviewAtUtc);
        });
        Assert.Single((await host.ResolveAsync(Request)).Matches);
    }

    private static async Task WaitAssessmentAsync(DictionaryVerbFlowDatabase database, DictionaryAiWorkStatus status)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            await using var db = database.Open();
            if (await db.DictionaryAiWorkItems.AnyAsync(item => item.SchemaVersion == DictionaryAiIdentityContract.CoverageSchema
                && item.Status == status, timeout.Token)) return;
            await Task.Delay(25, timeout.Token);
        }
    }


    private static async Task<DictionaryVerbFlowDatabase> CreateAsync()
    {
        var database = await DictionaryVerbFlowDatabase.CreateAsync();
        database.Clock.UtcNow = new(database.Clock.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc);
        return database;
    }

    private static async Task<Guid[]> SeedAsync(DictionaryVerbFlowDatabase database, int count,
        bool translated, bool typed = true)
    {
        await using var db = database.Open();
        var german = await db.Languages.SingleAsync(item => item.Code == "de");
        var english = await db.Languages.SingleAsync(item => item.Code == "en");
        var verb = await db.PartsOfSpeech.SingleAsync(item => item.Code == "verb");
        var word = new Word("umfahren", german.Id);
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            var owner = word.AddLexeme(verb.Id, lexemeKey: "imported_" + index,
                featuresJson: typed ? JsonSerializer.Serialize(new { lexiloopIdentity = Identity(index == 0) }, Json) : null);
            ids.Add(owner.Id);
            var sense = owner.AddSense(german.Id, index == 0 ? "umstoßen" : "herumfahren");
            if (translated) sense.AddTranslation(english.Id, index == 0 ? "knock over" : "drive around");
        }
        db.Words.Add(word);
        await db.SaveChangesAsync();
        return ids.ToArray();
    }

    private static async Task<Dictionary<Guid, string?>> KeysAsync(DictionaryVerbFlowDatabase database)
    {
        await using var db = database.Open();
        return await db.WordLexemes.ToDictionaryAsync(item => item.Id, item => item.LexemeKey);
    }

    private sealed class Host(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        internal WebApplication App => app;
        internal HttpClient Client => client;
        internal static async Task<Host> StartAsync(DictionaryVerbFlowDatabase database, State state, bool assessment = false)
        {
            var root = Path.GetPathRoot(Path.GetTempPath())!;
            Assert.False(File.Exists(Path.Combine(root, ".env")));
            Assert.False(File.Exists(Path.Combine(root, "backend", ".env")));
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Testing", ContentRootPath = root,
                ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
            });
            builder.Configuration.Sources.Clear();
            await using (var db = database.Open())
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    { ["ConnectionStrings:LexiLoopDb"] = db.Database.GetConnectionString() });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
            builder.Services.AddInfrastructure(builder.Configuration, root);
            builder.Services.RemoveAll<LexiLoopDbContext>();
            builder.Services.RemoveAll<DbContextOptions<LexiLoopDbContext>>();
            builder.Services.AddSingleton(database.Options);
            builder.Services.AddScoped(_ => database.Open());
            builder.Services.RemoveAll<IDateTimeProvider>();
            builder.Services.AddSingleton<IDateTimeProvider>(database.Clock);
            builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryAiRuntimePolicy(true, "v2")));
            builder.Services.Replace(ServiceDescriptor.Singleton(new DictionaryCoreCoveragePolicy(assessment, ProtocolVersion: "v2")));
            builder.Services.RemoveAll<OpenAiDictionaryTransport>();
            builder.Services.AddSingleton(_ => new OpenAiDictionaryTransport(new HttpClient(new Handler(state)),
                () => "synthetic-test-credential"));
            builder.Services.RemoveAll<OpenAiDictionaryProvider>();
            builder.Services.AddScoped(services => new OpenAiDictionaryProvider(
                services.GetRequiredService<OpenAiDictionaryTransport>(), services.GetRequiredService<OpenAiDictionaryCallLimiter>(),
                services.GetServices<IDictionaryAiWorkAuthorizer>(), true, new ProviderClock(database.Clock)));
            builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
            var application = builder.Build();
            application.MapControllers();
            await application.StartAsync();
            var address = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new(application, new HttpClient { BaseAddress = new(address), Timeout = TimeSpan.FromSeconds(30) });
        }

        internal async Task<DictionaryResolutionResultDto> ResolveAsync(DictionaryResolutionRequest request)
        {
            using var response = await client.PostAsJsonAsync("/api/dictionary/resolve", request);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, body);
            return JsonSerializer.Deserialize<DictionaryResolutionResultDto>(body, Json)!;
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await app.DisposeAsync();
        }
    }

    private sealed class ProviderClock(DictionaryVerbFlowDatabase.TestClock clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(clock.UtcNow);
    }

    private sealed class State
    {
        internal string Lemma = "umfahren";
        internal string? Failure;
        internal bool BlockQuery;
        internal bool BlockCoverage;
        internal bool TargetLookup;
        internal readonly ConcurrentQueue<string> Generations = new();
        internal readonly TaskCompletionSource QueryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource QueryRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource CoverageEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource CoverageRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Handler(State state) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            Assert.Equal("api.openai.com", message.RequestUri!.Host);
            using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(token));
            if (message.RequestUri.AbsolutePath.EndsWith("/input_tokens", StringComparison.Ordinal))
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            using var input = JsonDocument.Parse(body.RootElement.GetProperty("input").GetString()!);
            var request = input.RootElement;
            var schema = request.GetProperty("schemaVersion").GetString()!;
            var stage = request.GetProperty("stage").GetString()!;
            var data = request.GetProperty("existingData");
            state.Generations.Enqueue(schema == DictionaryAiCoreQualityContract.SchemaVersion ? "core_quality" : stage);
            object result;
            if (schema == DictionaryAiCoreQualityContract.SchemaVersion)
                result = new DictionaryAiCoreQualityResult(schema, stage, "completed",
                    new(request.GetProperty("candidates").EnumerateArray().Select(item => new DictionaryAiCoreQualityAssessment(
                        item.GetProperty("reference").GetString()!, "pass", [], null)).ToArray()), [], null);
            else if (stage == "query_resolution")
            {
                state.QueryEntered.TrySetResult();
                if (state.BlockQuery) await state.QueryRelease.Task.WaitAsync(token);
                var text = request.GetProperty("queryText").GetString()!;
                var candidates = new List<DictionaryAiIdentityCandidate>();
                foreach (var separable in new[] { true, false })
                {
                    var identity = Identity(separable);
                    var existing = data.EnumerateArray().Where(item =>
                        item.GetProperty("lexicalIdentity").ValueKind != JsonValueKind.Null
                        && item.GetProperty("lexicalIdentity").GetProperty("variantCode").GetString() == identity.VariantCode)
                        .Select(item => item.GetProperty("reference").GetString()).FirstOrDefault();
                    candidates.Add(new(state.Lemma, "verb", "word", text == state.Lemma ? "headword" : "inflected_form",
                        text, separable ? "separable" : "inseparable",
                        state.Failure == "forged_reference" ? "not_supplied" : existing, identity));
                }
                result = new DictionaryAiIdentityQueryResult(state.Failure == "v1_response"
                    ? DictionaryAiQueryResolutionContract.SchemaVersion : schema, stage, "completed", new("word", candidates), [], null);
            }
            else
            {
                var owner = stage is "grammar_morphology" or "lexical_relations" or "pronunciation"
                    ? data.GetProperty("lexeme") : data;
                var separable = owner.GetProperty("lexicalIdentity").GetProperty("variantCode").GetString() == "separable_prefix_stress";
                var senses = owner.GetProperty("senses").EnumerateArray().ToArray();
                var senseRefs = senses.Select(item => item.GetProperty("reference").GetString()!).ToArray();
                var translationRefs = senses.Where(item => item.TryGetProperty("translations", out _))
                    .SelectMany(item => item.GetProperty("translations").EnumerateArray())
                    .Select(item => item.GetProperty("reference").GetString()!).ToArray();
                if ((schema == DictionaryAiIdentityContract.CoverageSchema || schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion))
                {
                    state.CoverageEntered.TrySetResult();
                    if (state.BlockCoverage) await state.CoverageRelease.Task.WaitAsync(token);
                    result = new DictionaryCoreCoverageResult(schema, stage, "completed",
                        new("assessed", senseRefs, [], translationRefs, []), [], null);
                }
                else result = stage switch
                {
                    "sense_inventory" => new DictionaryAiSenseInventoryResult(schema, stage, "completed",
                        new(senseRefs, senses.Length == 0 ? [new(separable ? "umstoßen" : "herumfahren", "de", null, null, null)] : []), [], null),
                    "translation_completion" => new DictionaryAiTranslationCompletionResult(schema, stage, "completed",
                        new(translationRefs, senses.Where(item => item.GetProperty("translations").GetArrayLength() == 0)
                            .Select(item => new DictionaryAiNewTranslation(item.GetProperty("reference").GetString()!,
                                separable ? "knock over" : "drive around", "en", null, null,
                                state.TargetLookup ? new("drive", "verb", "word", [new("drives", "present")]) : null)).ToArray()), [], null),
                    "grammar_morphology" => new DictionaryAiGrammarResult(schema, stage, "completed",
                        new(data.GetProperty("forms").EnumerateArray().Select(item => item.GetProperty("reference").GetString()!).ToArray(),
                            [], [], new([new("separability", "known", [separable ? "separable" : "non_separable"], null)], [], [], [])), [], null),
                    "lexical_relations" => new DictionaryAiLexicalRelationsResult(schema, stage, "completed",
                        new(senseRefs.SelectMany(reference => new[] { "synonym", "antonym" }.Select(type =>
                            new DictionaryAiRelationAssessment(reference, type, "assessed", [], []))).ToArray()), [], null),
                    "pronunciation" => new DictionaryAiPronunciationResult(schema, stage, "completed",
                        new([], [new(null, state.Lemma, "de", separable ? "[ˈʊmfaːʁən]" : "[ʊmˈfaːʁən]", null, null, null)]), [], null),
                    _ => throw new InvalidOperationException(stage)
                };
            }
            if (schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion && result is DictionaryCoreCoverageResult legacy)
                result = new DictionaryCoreCoverageDiagnosticResult(schema, stage, legacy.Status, legacy.Data,
                    legacy.CorrectionProposals, legacy.ReasonCode, null);
            var payload = JsonSerializer.Serialize(result, result.GetType(), Json);
            return Reply(JsonSerializer.Serialize(new
            {
                model = body.RootElement.GetProperty("model").GetString(), status = "completed", error = (object?)null,
                incomplete_details = (object?)null,
                output = new[] { new { type = "message", role = "assistant", status = "completed",
                    content = new[] { new { type = "output_text", text = payload } } } },
                usage = new { input_tokens = 100, output_tokens = 10, output_tokens_details = new { reasoning_tokens = 0 } }
            }, Json));
        }

        private static HttpResponseMessage Reply(string content) => new(HttpStatusCode.OK)
            { Content = new StringContent(content, Encoding.UTF8, "application/json") };
    }
}

