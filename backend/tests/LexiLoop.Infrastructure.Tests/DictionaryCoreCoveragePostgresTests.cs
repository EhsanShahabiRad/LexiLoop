using System.Collections.Concurrent;
using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using static LexiLoop.Infrastructure.Tests.DictionaryRuntimeTestDatabase;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryCoreCoveragePostgresTests
{
    [DictionaryPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Assessment_commits_only_owned_additions_and_review_then_reuses_fresh_state(bool additions)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        rig.Provider.Additions = additions;
        var first = await rig.Resolution.ResolveAsync(Request);
        Assert.Equal("resolved", first.Status);
        Assert.Empty(rig.Provider.Calls);
        await using var before = database.Open();
        var oldSense = await before.WordSenses.SingleAsync();
        var oldTranslation = await before.SenseTranslations.SingleAsync();
        Assert.True(await rig.Service.ProcessNextAsync(default));
        await using var db = database.Open();
        Assert.Equal(additions ? 2 : 1, await db.WordSenses.CountAsync());
        Assert.Equal(additions ? 2 : 1, await db.SenseTranslations.CountAsync());
        Assert.True(await db.WordSenses.AnyAsync(sense => sense.Id == oldSense.Id && sense.DefinitionText == oldSense.DefinitionText));
        Assert.True(await db.SenseTranslations.AnyAsync(item => item.Id == oldTranslation.Id && item.TranslationText == oldTranslation.TranslationText));
        var states = await db.DictionaryComponentStates.ToArrayAsync();
        Assert.Equal(additions ? 3 : 2, states.Length);
        Assert.All(states, state =>
        {
            Assert.Equal(DictionaryComponentCoverageStatus.Complete, state.CoverageStatus);
            Assert.Equal(DictionaryComponentReviewStatus.AiReviewed, state.ReviewStatus);
            Assert.Equal(state.ContentRevision, state.ReviewedRevision);
            Assert.Equal(database.Clock.UtcNow, state.LastReviewedAtUtc);
            Assert.Equal(database.Clock.UtcNow.AddMonths(6), state.NextReviewAtUtc);
            Assert.Equal("de-verb-v1", state.CompletenessProfileVersion);
            Assert.NotNull(state.LastReviewSourceId);
        });
        var source = Assert.Single(await db.DictionarySources.ToArrayAsync());
        Assert.Equal(DictionarySourceKind.Generated, source.Kind);
        Assert.Contains(DictionaryCoreCoverageContract.PromptVersion, source.Version!);
        Assert.Contains(DictionaryCoreCoverageContract.LimitsVersion, source.Version!);
        var work = Assert.Single(await db.DictionaryAiWorkItems.ToArrayAsync());
        Assert.Equal(DictionaryAiWorkStatus.Succeeded, work.Status);
        Assert.Equal(1, work.AttemptCount);
        Assert.Null(work.LeaseToken);
        Assert.Null(work.LeaseExpiresAtUtc);
        Assert.Equal(source.Id, work.ProviderSourceId);
        var second = await rig.Resolution.ResolveAsync(Request);
        Assert.Equal(additions ? 2 : 1, second.Matches[0].Lexeme.Senses.Count);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        Assert.Single(rig.Provider.Calls);
        Assert.Equal(1, await db.DictionaryAiWorkItems.CountAsync());
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.UserMeanings.CountAsync());
        Assert.Equal(0, await db.Collections.CountAsync());
        Assert.Equal(0, await db.CollectionItems.CountAsync());
        Assert.Equal(0, await db.ExampleSentences.CountAsync());
        Assert.Empty(await db.WordSenses.Where(sense => sense.WordLexeme.Word.LanguageId ==
            db.Languages.Where(language => language.Code == "en").Select(language => language.Id).Single()).ToArrayAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData(2026, 8, 31, 2027, 2, 28)]
    [InlineData(2027, 8, 31, 2028, 2, 29)]
    [InlineData(2026, 11, 24, 2027, 5, 24)]
    public async Task Calendar_month_expiry_is_reused_before_and_due_exactly_at_boundary(
        int year, int month, int day, int nextYear, int nextMonth, int nextDay)
    {
        var database = await SeedAsync();
        database.Clock.UtcNow = new(year, month, day, 12, 0, 0, DateTimeKind.Utc);
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        var next = new DateTime(nextYear, nextMonth, nextDay, 12, 0, 0, DateTimeKind.Utc);
        await using (var db = database.Open())
        {
            Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), state => Assert.Equal(next, state.NextReviewAtUtc));
        }

        database.Clock.UtcNow = next.AddTicks(-1);
        await rig.Resolution.ResolveAsync(Request);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        database.Clock.UtcNow = next;
        await rig.Resolution.ResolveAsync(Request);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        Assert.Equal(2, rig.Provider.Calls.Count);
    }

    [DictionaryPostgresTheory]
    [InlineData("revision")]
    [InlineData("profile")]
    [InlineData("unreviewed")]
    [InlineData("review_date")]
    public async Task Relevant_state_changes_invalidate_the_remaining_interval(string change)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        await rig.Service.ProcessNextAsync(default);
        await using var db = database.Open();
        var inventory = db.DictionaryComponentStates.Where(state => state.ComponentType == DictionaryComponentType.SenseInventory);
        if (change == "revision")
        {
            await inventory.ExecuteUpdateAsync(set => set.SetProperty(state => state.ContentRevision, state => state.ContentRevision + 1));
        }
        else if (change == "profile")
        {
            await inventory.ExecuteUpdateAsync(set => set.SetProperty(state => state.CompletenessProfileVersion, "old-profile"));
        }
        else if (change == "unreviewed")
        {
            await inventory.ExecuteUpdateAsync(set => set.SetProperty(state => state.ReviewStatus, DictionaryComponentReviewStatus.Unreviewed));
        }
        else
        {
            await inventory.ExecuteUpdateAsync(set => set.SetProperty(state => state.NextReviewAtUtc, (DateTime?)null));
        }

        await rig.Resolution.ResolveAsync(Request);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        Assert.Equal(2, rig.Provider.Calls.Count);
    }

    [DictionaryPostgresFact]
    public async Task Unrelated_components_and_other_reference_state_do_not_invalidate_core_freshness()
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        await rig.Service.ProcessNextAsync(default);
        await using var db = database.Open();
        var lexeme = await db.WordLexemes.Include(item => item.Senses).Include(item => item.Word).SingleAsync(item => item.Word.Text == "gehen");
        var german = await db.Languages.SingleAsync(language => language.Code == "de");
        db.DictionaryComponentStates.Add(lexeme.AddComponentState(DictionaryComponentType.GrammarMorphology,
            DictionaryComponentCoverageStatus.Partial, DictionaryComponentReviewStatus.Unreviewed, "legacy-import-v1"));
        db.DictionaryComponentStates.Add(lexeme.AddComponentState(DictionaryComponentType.Translations,
            DictionaryComponentCoverageStatus.Partial, DictionaryComponentReviewStatus.NeedsReview, "legacy-import-v1",
            lexeme.Senses.Single(), german.Id));
        await db.SaveChangesAsync();
        await rig.Resolution.ResolveAsync(Request);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        Assert.Single(rig.Provider.Calls);
        Assert.All(await db.DictionaryComponentStates.Where(state => state.ComponentType == DictionaryComponentType.GrammarMorphology
            || state.ReferenceLanguageId == german.Id).ToArrayAsync(), state => Assert.Null(state.LastReviewedAtUtc));
    }

    [DictionaryPostgresTheory]
    [InlineData(DictionaryComponentReviewStatus.NeedsReview, false)]
    [InlineData(DictionaryComponentReviewStatus.Rejected, false)]
    [InlineData(DictionaryComponentReviewStatus.NeedsReview, true)]
    [InlineData(DictionaryComponentReviewStatus.Rejected, true)]
    public async Task Manual_blocks_are_preserved_before_enqueue_and_after_queue(
        DictionaryComponentReviewStatus review, bool afterQueue)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await using var db = database.Open();
        if (afterQueue)
        {
            await rig.Resolution.ResolveAsync(Request);
        }
        else
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            db.DictionaryComponentStates.Add(lexeme.AddComponentState(DictionaryComponentType.SenseInventory,
                DictionaryComponentCoverageStatus.Partial, DictionaryComponentReviewStatus.Unreviewed, "legacy-import-v1"));
            await db.SaveChangesAsync();
        }

        await db.DictionaryComponentStates.Where(state => state.ComponentType == DictionaryComponentType.SenseInventory)
            .ExecuteUpdateAsync(set => set.SetProperty(state => state.ReviewStatus, review));
        Assert.Equal("resolved", (await rig.Resolution.ResolveAsync(Request)).Status);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        Assert.Empty(rig.Provider.Calls);
        Assert.Equal(review, (await db.DictionaryComponentStates.AsNoTracking().SingleAsync(state =>
            state.ComponentType == DictionaryComponentType.SenseInventory)).ReviewStatus);
    }

    [DictionaryPostgresTheory]
    [InlineData("provider")]
    [InlineData("correction")]
    [InlineData("uncertain")]
    [InlineData("invalid_reference")]
    public async Task Failed_assessment_preserves_data_and_review_and_observes_failure_cooldown(string failure)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        rig.Provider.Failure = failure;
        await rig.Resolution.ResolveAsync(Request);
        var before = await StatesAsync(database);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        Assert.Equal(before, await StatesAsync(database));
        await using var db = database.Open();
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal(1, await db.SenseTranslations.CountAsync());
        Assert.Empty(await db.DictionarySources.ToArrayAsync());
        Assert.Equal(DictionaryAiWorkStatus.Failed, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
        await rig.Resolution.ResolveAsync(Request);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        database.Clock.UtcNow = database.Clock.UtcNow.AddMinutes(15).AddTicks(-1);
        await rig.Resolution.ResolveAsync(Request);
        Assert.False(await rig.Service.ProcessNextAsync(default));
        database.Clock.UtcNow = database.Clock.UtcNow.AddTicks(1);
        rig.Provider.Failure = null;
        await rig.Resolution.ResolveAsync(Request);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        Assert.Equal(2, rig.Provider.Calls.Count);
    }

    [DictionaryPostgresTheory]
    [InlineData("word_senses", false)]
    [InlineData("sense_translations", false)]
    [InlineData("dictionary_sources", false)]
    [InlineData("dictionary_component_states", true)]
    [InlineData("dictionary_ai_work_items", true)]
    public async Task Failure_after_each_write_group_rolls_back_additions_provenance_and_reviews(string table, bool update)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        var work = (await rig.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default))!;
        var before = await StatesAsync(database);
        if (update)
        {
            database.Fault.FailAfterUpdate = table;
        }
        else
        {
            database.Fault.FailAfterTable = table;
        }

        var result = DictionaryCoreCoverageTests.Result((DictionaryCoreCoverageRequest)work.Request, true);
        if (update)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Store.CommitCoverageAsync(work, result, 6, default));
        }
        else
        {
            var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() =>
                rig.Store.CommitCoverageAsync(work, result, 6, default));
            Assert.Equal("persistence_unavailable", failure.ReasonCode);
        }
        Assert.Equal(before, await StatesAsync(database));
        await using var db = database.Open();
        Assert.Equal(1, await db.WordSenses.CountAsync());
        Assert.Equal(1, await db.SenseTranslations.CountAsync());
        Assert.Equal(1, await db.Words.CountAsync());
        Assert.Empty(await db.DictionarySources.ToArrayAsync());
        Assert.Equal(DictionaryAiWorkStatus.InProgress, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresFact]
    public async Task Ten_alias_searches_and_workers_share_one_durable_assessment_owner()
    {
        var database = await SeedAsync();
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            db.WordForms.Add(lexeme.AddForm("present_3sg", "geht"));
            await db.SaveChangesAsync();
        }

        var calls = new ConcurrentBag<FakeProvider>();
        await Task.WhenAll(Enumerable.Range(0, 10).Select(async index =>
        {
            using var rig = new Rig(database);
            calls.Add(rig.Provider);
            var request = index % 3 == 0 ? new DictionaryResolutionRequest("go", "en", "de", "en")
                : new(index % 3 == 1 ? "geht" : "gehen", "de", "de", "en");
            Assert.Equal("resolved", (await rig.Resolution.ResolveAsync(request)).Status);
        }));
        await using (var db = database.Open())
        {
            Assert.Single(await db.DictionaryAiWorkItems.ToArrayAsync());
        }

        await Task.WhenAll(Enumerable.Range(0, 10).Select(async index =>
        {
            using var rig = new Rig(database);
            calls.Add(rig.Provider);
            await rig.Service.ProcessNextAsync(default);
        }));
        Assert.Equal(1, calls.Sum(provider => provider.Calls.Count));
        await using var final = database.Open();
        Assert.Equal(DictionaryAiWorkStatus.Succeeded, (await final.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresFact]
    public async Task Pending_work_survives_a_new_scope_and_expired_lease_rejects_the_stale_owner()
    {
        var database = await SeedAsync();
        using var original = new Rig(database);
        await original.Resolution.ResolveAsync(Request);
        var old = (await original.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default))!;
        database.Clock.UtcNow = database.Clock.UtcNow.AddSeconds(121);
        using var resumed = new Rig(database);
        var next = (await resumed.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default))!;
        Assert.Equal(old.Permit.WorkItemId, next.Permit.WorkItemId);
        Assert.NotEqual(old.Permit.LeaseToken, next.Permit.LeaseToken);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => original.Store.CommitCoverageAsync(old,
            DictionaryCoreCoverageTests.Result((DictionaryCoreCoverageRequest)old.Request), 6, default));
        await resumed.Store.CommitCoverageAsync(next,
            DictionaryCoreCoverageTests.Result((DictionaryCoreCoverageRequest)next.Request), 6, default);
        Assert.Equal("resolved", (await resumed.Resolution.ResolveAsync(Request)).Status);
        Assert.False(await resumed.Service.ProcessNextAsync(default));
    }

    [DictionaryPostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concurrent_content_or_review_metadata_change_discards_obsolete_assessment(bool reviewOnly)
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        rig.Provider.Before = async (request, token) =>
        {
            await using var db = database.Open();
            if (reviewOnly)
            {
                await db.DictionaryComponentStates.Where(state => state.ComponentType == DictionaryComponentType.SenseInventory)
                    .ExecuteUpdateAsync(set => set.SetProperty(state => state.NextReviewAtUtc, database.Clock.UtcNow.AddDays(1)), token);
            }
            else
            {
                await db.WordSenses.ExecuteUpdateAsync(set => set.SetProperty(sense => sense.UsageNote, "Concurrent canonical writer"), token);
            }
        };
        Assert.True(await rig.Service.ProcessNextAsync(default));
        await using var final = database.Open();
        Assert.All(await final.DictionaryComponentStates.ToArrayAsync(), state => Assert.Null(state.LastReviewedAtUtc));
        Assert.Empty(await final.DictionarySources.ToArrayAsync());
        Assert.Equal(DictionaryAiWorkStatus.Failed, (await final.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresFact]
    public async Task Search_returns_usable_data_while_provider_is_blocked_and_shutdown_cancels_without_freshness()
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Provider.Before = async (request, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        await rig.Resolution.ResolveAsync(Request);
        using var shutdown = new CancellationTokenSource();
        var running = rig.Service.ProcessNextAsync(shutdown.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using (var search = new Rig(database))
        {
            var hit = await search.Resolution.ResolveAsync(Request).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("resolved", hit.Status);
            Assert.Empty(search.Provider.Calls);
        }

        shutdown.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        await using var db = database.Open();
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), state => Assert.Null(state.LastReviewedAtUtc));
        Assert.Equal(DictionaryAiWorkStatus.Cancelled, (await db.DictionaryAiWorkItems.SingleAsync()).Status);
    }

    [DictionaryPostgresFact]
    public async Task Missing_core_claim_cancels_queued_assessment_but_cannot_overlap_a_live_assessment()
    {
        var database = await SeedAsync();
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            var german = await db.Languages.SingleAsync(language => language.Code == "de");
            db.WordSenses.Add(lexeme.AddSense(german.Id, "einen Ort verlassen"));
            await db.SaveChangesAsync();
        }

        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        var core = await rig.Store.AcquireAsync(Request, Candidate, "translation_completion",
            database.Clock.UtcNow.AddSeconds(60), default);
        Assert.NotNull(core);
        await using (var db = database.Open())
        {
            Assert.Equal(DictionaryAiWorkStatus.Cancelled, (await db.DictionaryAiWorkItems.SingleAsync(item =>
                item.SchemaVersion == DictionaryCoreCoverageContract.SchemaVersion)).Status);
        }

        await rig.Store.FinishAsync(core!, "cancelled", default);
        database.Clock.UtcNow = database.Clock.UtcNow.AddMinutes(16);
        await rig.Resolution.ResolveAsync(Request);
        var coverage = await rig.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default);
        Assert.NotNull(coverage);
        using var contender = new Rig(database);
        Assert.Null(await contender.Store.AcquireAsync(Request, Candidate, "translation_completion",
            database.Clock.UtcNow.AddSeconds(60), default));
    }

    [DictionaryPostgresFact]
    public async Task Queue_saturation_leaves_the_next_usable_owner_available_and_unmarked()
    {
        var database = await CreateAsync();
        var ids = new List<Guid>();
        await using (var db = database.Open())
        {
            var german = await db.Languages.SingleAsync(language => language.Code == "de");
            var english = await db.Languages.SingleAsync(language => language.Code == "en");
            var verb = await db.PartsOfSpeech.SingleAsync(part => part.Code == "verb");
            for (var index = 0; index < 101; index++)
            {
                var word = new Word("verb" + index, german.Id);
                var lexeme = word.AddLexeme(verb.Id);
                lexeme.AddSense(german.Id, "Test definition").AddTranslation(english.Id, "test translation");
                db.Words.Add(word);
                ids.Add(lexeme.Id);
            }

            await db.SaveChangesAsync();
        }

        using var rig = new Rig(database);
        foreach (var id in ids)
        {
            await rig.Store.EnqueueAsync([id], default);
        }

        var hit = await rig.Resolution.ResolveAsync(new("verb100", "de", "de", "en"));
        Assert.Equal("resolved", hit.Status);
        await using var final = database.Open();
        Assert.Equal(100, await final.DictionaryAiWorkItems.CountAsync());
        Assert.Empty(await final.DictionaryComponentStates.Where(state => state.WordLexemeId == ids[100]).ToArrayAsync());
        Assert.Empty(rig.Provider.Calls);
    }

    [DictionaryPostgresFact]
    public async Task Existing_untranslated_sense_is_completed_without_recreating_the_inventory()
    {
        var database = await SeedAsync();
        Guid missingId;
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            var german = await db.Languages.SingleAsync(language => language.Code == "de");
            var sense = lexeme.AddSense(german.Id, "einen Ort verlassen");
            missingId = sense.Id;
            db.WordSenses.Add(sense);
            await db.SaveChangesAsync();
        }

        using var rig = new Rig(database);
        Assert.Single((await rig.Resolution.ResolveAsync(Request)).Matches[0].Lexeme.Senses);
        Assert.True(await rig.Service.ProcessNextAsync(default));
        var result = await rig.Resolution.ResolveAsync(Request);
        Assert.Equal(2, result.Matches[0].Lexeme.Senses.Count);
        Assert.Contains(result.Matches[0].Lexeme.Senses, sense => sense.Id == missingId && sense.Translations.Count > 0);
        await using var final = database.Open();
        Assert.Equal(2, await final.WordSenses.CountAsync());
    }

    [DictionaryPostgresFact]
    public async Task New_sense_invalidates_but_does_not_review_dependent_optional_components()
    {
        var database = await SeedAsync();
        using var rig = new Rig(database);
        await rig.Resolution.ResolveAsync(Request);
        await using (var db = database.Open())
        {
            var lexeme = await db.WordLexemes.SingleAsync();
            foreach (var type in new[] { DictionaryComponentType.GrammarMorphology, DictionaryComponentType.LexicalRelations })
            {
                db.DictionaryComponentStates.Add(lexeme.AddComponentState(type, DictionaryComponentCoverageStatus.Complete,
                    DictionaryComponentReviewStatus.Unreviewed, "de-verb-v1"));
            }

            await db.SaveChangesAsync();
        }

        rig.Provider.Additions = true;
        Assert.True(await rig.Service.ProcessNextAsync(default));
        await using var final = database.Open();
        Assert.All(await final.DictionaryComponentStates.Where(state => state.ComponentType == DictionaryComponentType.GrammarMorphology
            || state.ComponentType == DictionaryComponentType.LexicalRelations).ToArrayAsync(), state =>
        {
            Assert.Equal(2, state.ContentRevision);
            Assert.Equal(DictionaryComponentCoverageStatus.Partial, state.CoverageStatus);
            Assert.Null(state.ReviewedRevision);
            Assert.Null(state.LastReviewedAtUtc);
        });
    }

    [DictionaryPostgresFact]
    public async Task Restart_does_not_reset_the_two_attempt_cap_or_allow_an_expired_owner()
    {
        var database = await SeedAsync();
        using var original = new Rig(database);
        await original.Resolution.ResolveAsync(Request);
        var work = (await original.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default))!;
        await original.Store.RecordAttemptAsync(work.Scope, work.Permit, default);
        await original.Store.RecordAttemptAsync(work.Scope, work.Permit, default);
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => original.Store.RecordAttemptAsync(work.Scope, work.Permit, default));
        database.Clock.UtcNow = database.Clock.UtcNow.AddSeconds(121);
        using var restarted = new Rig(database);
        Assert.Null(await restarted.Store.AcquireNextAsync(database.Clock.UtcNow.AddSeconds(180), default));
        await using var db = database.Open();
        var row = await db.DictionaryAiWorkItems.SingleAsync();
        Assert.Equal(2, row.AttemptCount);
        Assert.Equal(DictionaryAiWorkStatus.Failed, row.Status);
        Assert.Equal("assessment_attempt_limit", row.LastFailureCode);
        Assert.All(await db.DictionaryComponentStates.ToArrayAsync(), state => Assert.Null(state.LastReviewedAtUtc));
    }

    private static async Task<DictionaryRuntimeTestDatabase> SeedAsync()
    {
        var database = await CreateAsync();
        database.Clock.UtcNow = new DateTime(database.Clock.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc);
        await database.SeedAsync();
        return database;
    }

    private static async Task<string> StatesAsync(DictionaryRuntimeTestDatabase database)
    {
        await using var db = database.Open();
        return JsonSerializer.Serialize(await db.DictionaryComponentStates.AsNoTracking().OrderBy(state => state.Id)
            .Select(state => new
            {
                state.Id, state.ComponentType, state.WordSenseId, state.ReferenceLanguageId,
                state.CoverageStatus, state.ReviewStatus, state.ContentRevision, state.ReviewedRevision,
                state.CompletenessProfileVersion, state.LastReviewSourceId, state.LastReviewedAtUtc,
                state.NextReviewAtUtc, state.CreatedAtUtc, state.UpdatedAtUtc
            }).ToArrayAsync());
    }

    private sealed class Rig : IDisposable
    {
        private readonly LexiLoop.Infrastructure.Persistence.LexiLoopDbContext db;
        internal readonly EfDictionaryAiRuntimeStore Store;
        internal readonly FakeProvider Provider;
        internal readonly DictionaryCoreCoverageService Service;
        internal readonly DictionaryResolutionService Resolution;

        internal Rig(DictionaryRuntimeTestDatabase database)
        {
            db = database.Open();
            Store = new(database.Options, database.Clock);
            Provider = new(Store);
            Service = new(Store, Store, Provider, database.Clock, new(true));
            var canonical = new EfDictionaryLookupService(db, new FakeCurrentUserService());
            Resolution = new(canonical, database.Clock, new(256, "de-verb-v1"), coverage: Service);
        }

        public void Dispose() => db.Dispose();
    }

    private sealed class FakeProvider(EfDictionaryAiRuntimeStore store) : IDictionaryCoreCoverageProvider
    {
        internal readonly ConcurrentQueue<DictionaryCoreCoverageRequest> Calls = new();
        internal bool Additions;
        internal string? Failure;
        internal Func<DictionaryCoreCoverageRequest, CancellationToken, Task>? Before;

        public async Task<DictionaryCoreCoverageResult> AssessAsync(DictionaryCoreCoverageRequest request,
            CancellationToken cancellationToken = default)
        {
            var scope = new DictionaryAiWorkScope(request.Stage, request.SchemaVersion, request.CompletenessProfileVersion,
                request.QueryText, request.QueryLanguage, "de", "en", request.ExistingData.LexemeRef);
            var permit = await store.GetPermitAsync(scope, cancellationToken)
                ?? throw new DictionaryAiProviderException("work_not_owned");
            await store.RecordAttemptAsync(scope, permit, cancellationToken);
            Calls.Enqueue(request);
            if (Before is not null)
            {
                await Before(request, cancellationToken);
            }

            if (Failure == "provider")
            {
                throw new DictionaryAiProviderException("provider_unavailable");
            }

            var result = DictionaryCoreCoverageTests.Result(request, Additions);
            var missing = request.ExistingData.Senses.Where(sense => sense.Translations.Count == 0)
                .Select(sense => new DictionaryAiNewTranslation(sense.Reference, "depart", "en", null, null, null));
            result = result with { Data = result.Data! with { NewTranslations = result.Data!.NewTranslations.Concat(missing).ToArray() } };
            return Failure switch
            {
                "uncertain" => result with { Status = "uncertain", Data = null, ReasonCode = "insufficient_confidence" },
                "correction" => result with { CorrectionProposals = [new(request.ExistingData.Senses[0].Reference,
                    "meaning_mismatch", null, null)] },
                "invalid_reference" => result with { Data = result.Data! with { AcceptedSenseRefs = ["unknown_sense"] } },
                _ => result
            };
        }
    }
}
