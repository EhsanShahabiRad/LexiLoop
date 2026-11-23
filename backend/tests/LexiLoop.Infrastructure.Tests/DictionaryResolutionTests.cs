using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryResolutionTests
{
    private static readonly DateTime Now = new(2026, 11, 23, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("gehen", "de", "headword")]
    [InlineData("ging", "de", "inflected_form")]
    [InlineData("go", "en", "reference_translation")]
    [InlineData("going", "en", "reference_translation")]
    [InlineData("walk", "en", "reference_translation")]
    public async Task Canonical_resolution_handles_both_directions_without_provider_or_writes(
        string text, string queryLanguage, string matchType)
    {
        await using var db = Database();
        var data = await Seed(db);
        db.ChangeTracker.Clear();
        var service = Service(new EfDictionaryLookupService(db, new CurrentUser()));
        var result = await service.ResolveAsync(new(text, queryLanguage, "de", "en"));

        Assert.Equal("resolved", result.Status);
        var match = Assert.Single(result.Matches);
        Assert.Equal(matchType, match.MatchType);
        Assert.Equal(data.Lexeme.Id, match.Lexeme.Id);
        Assert.Equal("de", match.Word.LanguageCode);
        Assert.All(match.Lexeme.Senses, sense => Assert.All(sense.Translations,
            translation => Assert.Equal("en", translation.TargetLanguageCode)));
        Assert.All(match.Lexeme.Senses.SelectMany(sense => sense.Translations), translation => Assert.False(translation.IsSaved));
        Assert.Single(match.Lexeme.Senses);
        Assert.Equal("word", match.Lexeme.EntryKind);
        Assert.Single(match.Lexeme.LexicalRelations);
        Assert.Equal("de", match.Lexeme.LexicalRelations[0].TargetLanguage);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(2, await db.Words.CountAsync());
        Assert.Equal(3, await db.WordSenses.CountAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
        Assert.Empty(await db.DictionaryAiWorkItems.ToArrayAsync());
        if (queryLanguage == "de" && text == "ging")
        {
            Assert.Single(match.MatchedFormIds);
        }
        if (queryLanguage == "en")
        {
            Assert.Empty(match.MatchedFormIds);
            Assert.All(match.Lexeme.Forms, form => Assert.NotEqual("going", form.FormText));
        }
    }

    [Fact]
    public async Task Missing_translation_or_POS_never_counts_as_a_usable_result()
    {
        await using var db = Database();
        var data = await Seed(db);
        var word = new Word("fehlen", data.German.Id);
        word.AddLexeme(data.Verb.Id).AddSense().AddTranslation(data.French.Id, "manquer");
        var unknown = new Word("unbekannt", data.German.Id);
        unknown.AddLexeme().AddSense().AddTranslation(data.English.Id, "unknown");
        db.Words.AddRange(word, unknown);
        await db.SaveChangesAsync();
        foreach (var text in new[] { "fehlen", "unbekannt", "missing" })
        {
            var result = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
                .ResolveAsync(new(text, "de", "de", "en"));
            Assert.Equal("not_found", result.Status);
            Assert.Empty(result.Matches);
        }
        Assert.Equal(4, await db.Words.CountAsync());
    }

    [Fact]
    public async Task Reference_forms_respect_linked_target_lexeme_and_preserve_source_ambiguity()
    {
        await using var db = Database();
        var data = await Seed(db);
        var targetNoun = data.Target.AddLexeme(data.Verb.Id);
        targetNoun.AddForm("variant", "gone");
        var wrong = new Word("falsch", data.German.Id);
        wrong.AddLexeme(data.Verb.Id).AddSense().AddTranslation(data.English.Id, "other",
            targetWord: data.Target, targetWordLexeme: targetNoun);
        var other = new Word("laufen", data.German.Id);
        other.AddLexeme(data.Verb.Id).AddSense().AddTranslation(data.English.Id, "walk");
        db.Words.AddRange(wrong, other);
        await db.SaveChangesAsync();
        var service = Service(new EfDictionaryLookupService(db, new CurrentUser()));
        var going = await service.ResolveAsync(new("going", "en", "de", "en"));
        Assert.Equal(data.Lexeme.Id, Assert.Single(going.Matches).Lexeme.Id);
        var walk = await service.ResolveAsync(new("walk", "en", "de", "en"));
        Assert.Equal(2, walk.Matches.Count);
        Assert.Equal(2, walk.Matches.Select(match => match.Lexeme.Id).Distinct().Count());
    }

    [Fact]
    public async Task Word_only_target_links_support_minimal_reference_identity()
    {
        await using var db = Database();
        var data = await Seed(db);
        var other = new Word("fahren", data.German.Id);
        other.AddLexeme(data.Verb.Id).AddSense().AddTranslation(data.English.Id, "travel",
            targetWord: data.Target);
        db.Words.Add(other);
        await db.SaveChangesAsync();
        var result = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("going", "en", "de", "en"));
        Assert.Equal(2, result.Matches.Count);
        Assert.Contains(result.Matches, match => match.Word.Text == "fahren");
    }

    [Fact]
    public async Task Component_state_scope_review_and_staleness_are_independent()
    {
        await using var db = Database();
        var data = await Seed(db);
        var sense = data.Lexeme.Senses.First();
        data.Lexeme.AddComponentState(DictionaryComponentType.GrammarMorphology,
            DictionaryComponentCoverageStatus.Complete, DictionaryComponentReviewStatus.Unreviewed,
            "de-verb-v1", reviewedRevision: 1, nextReviewAtUtc: Now.AddDays(1));
        data.Lexeme.AddComponentState(DictionaryComponentType.Translations,
            DictionaryComponentCoverageStatus.Partial, DictionaryComponentReviewStatus.NeedsReview,
            "de-verb-v1", sense, data.English.Id, contentRevision: 2, reviewedRevision: 1);
        data.Lexeme.AddComponentState(DictionaryComponentType.Examples,
            DictionaryComponentCoverageStatus.Missing, DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1", sense, data.French.Id);
        await db.SaveChangesAsync();
        var result = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("gehen", "de", "de", "en"));
        var states = Assert.Single(result.Matches).Lexeme.ComponentStates;
        Assert.Equal(2, states.Count);
        var grammar = states.Single(state => state.ComponentType == "grammar_morphology");
        Assert.False(grammar.IsStale);
        Assert.Equal("unreviewed", grammar.ReviewStatus);
        var translations = states.Single(state => state.ComponentType == "translations");
        Assert.True(translations.IsStale);
        Assert.Equal("needs_review", translations.ReviewStatus);
        Assert.Equal("en", translations.ReferenceLanguage);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("legacy-import-v1", true)]
    [InlineData("de-verb-v1", false)]
    public async Task Profile_version_and_review_due_date_are_evaluated_without_changing_rows(string? profile, bool stale)
    {
        await using var db = Database();
        var data = await Seed(db);
        data.Lexeme.AddComponentState(DictionaryComponentType.Pronunciations,
            DictionaryComponentCoverageStatus.Usable, DictionaryComponentReviewStatus.AiReviewed,
            profile ?? "de-verb-v1", reviewedRevision: 1,
            nextReviewAtUtc: profile is null ? Now.AddDays(1) : null);
        await db.SaveChangesAsync();
        var result = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("gehen", "de", "de", "en"));
        Assert.Equal(stale, Assert.Single(Assert.Single(result.Matches).Lexeme.ComponentStates).IsStale);
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task Invalid_input_is_rejected_before_any_store_access(DictionaryResolutionRequest? request)
    {
        var store = new FakeStore([]);
        var result = await Service(store).ResolveAsync(request);
        Assert.Equal("invalid_input", result.Status);
        Assert.Empty(result.Matches);
        Assert.Equal(0, store.Calls);
    }

    public static IEnumerable<object[]> InvalidRequests()
    {
        yield return [null!];
        var request = new DictionaryResolutionRequest("gehen", "de", "de", "en");
        yield return [request with { Text = null! }];
        yield return [request with { Text = "" }];
        yield return [request with { Text = new string('a', 257) }];
        yield return [request with { Text = "gehen\n" }];
        yield return [request with { Text = "\ud800" }];
        yield return [request with { QueryLanguage = "fr" }];
        yield return [request with { ReferenceLanguage = "de" }];
        yield return [request with { LearningLanguage = null! }];
        yield return [request with { QueryLanguage = "de/../en" }];
    }

    [Fact]
    public async Task Normalization_uses_existing_identity_rules_without_changing_learning_direction()
    {
        var store = new FakeStore([]);
        var result = await Service(store).ResolveAsync(new("  ge\u0301hen  ", " EN ", " DE ", " EN "));
        Assert.Equal("géhen", result.QueryText);
        Assert.Equal("en", result.QueryLanguage);
        Assert.Equal("de", store.Last!.LearningLanguage);
        Assert.Equal(Now, store.Last.UtcNow);
    }

    [Fact]
    public async Task Unsupported_languages_and_store_outages_have_safe_empty_statuses()
    {
        Assert.Equal("invalid_input", (await Service(new FakeStore([], new ApplicationValidationException("private")))
            .ResolveAsync(new("gehen", "de", "de", "en"))).Status);
        Assert.Equal("unavailable", (await Service(new FakeStore([], new DictionaryResolutionUnavailableException()))
            .ResolveAsync(new("gehen", "de", "de", "en"))).Status);
        await using var db = Database();
        await Seed(db);
        var unsupported = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("gehen", "de", "de", "xx"));
        Assert.Equal("invalid_input", unsupported.Status);
    }

    [Fact]
    public async Task Cancellation_and_unexpected_failures_are_not_reported_as_not_found()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var store = new FakeStore([]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service(store).ResolveAsync(new("gehen", "de", "de", "en"), cancellation.Token));
        Assert.Equal(0, store.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service(new FakeStore([], new InvalidOperationException("private")))
                .ResolveAsync(new("gehen", "de", "de", "en")));
    }

    [Theory]
    [InlineData("foreign_language")]
    [InlineData("missing_translation")]
    [InlineData("foreign_translation")]
    [InlineData("provider_match")]
    [InlineData("wrong_query_echo")]
    [InlineData("duplicate_lexeme")]
    public async Task Invalid_store_graphs_are_never_presented_as_canonical_success(string mutation)
    {
        await using var db = Database();
        await Seed(db);
        var canonical = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("gehen", "de", "de", "en"));
        var match = Assert.Single(canonical.Matches);
        var invalid = mutation switch
        {
            "foreign_language" => match with { Word = match.Word with { LanguageCode = "en" } },
            "missing_translation" => match with { Lexeme = match.Lexeme with
            {
                Senses = [match.Lexeme.Senses[0] with { Translations = [] }]
            } },
            "foreign_translation" => match with { Lexeme = match.Lexeme with
            {
                Senses = [match.Lexeme.Senses[0] with
                {
                    Translations = [match.Lexeme.Senses[0].Translations[0] with { TargetLanguageCode = "fr" }]
                }]
            } },
            "provider_match" => match with { MatchType = "provider_candidate" },
            "wrong_query_echo" => match with { MatchedText = "other" },
            _ => match
        };
        var matches = mutation == "duplicate_lexeme"
            ? new[] { invalid, invalid } : new[] { invalid };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service(new FakeStore(matches)).ResolveAsync(new("gehen", "de", "de", "en")));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public async Task Missing_review_or_due_review_is_stale_without_overwriting_coverage(
        bool reviewed, bool due, bool stale)
    {
        await using var db = Database();
        var data = await Seed(db);
        data.Lexeme.AddComponentState(DictionaryComponentType.Pronunciations,
            DictionaryComponentCoverageStatus.Complete, DictionaryComponentReviewStatus.HumanVerified,
            "de-verb-v1", reviewedRevision: reviewed ? 1 : null,
            nextReviewAtUtc: due ? Now : Now.AddDays(1));
        await db.SaveChangesAsync();
        var result = await Service(new EfDictionaryLookupService(db, new CurrentUser()))
            .ResolveAsync(new("gehen", "de", "de", "en"));
        var state = Assert.Single(Assert.Single(result.Matches).Lexeme.ComponentStates);
        Assert.Equal(stale, state.IsStale);
        Assert.Equal("complete", state.CoverageStatus);
        Assert.Equal("human_verified", state.ReviewStatus);
    }

    [Fact]
    public void Reference_discovery_translates_to_PostgreSQL_SQL_without_opening_a_connection()
    {
        var interceptor = new NoConnection();
        using var db = new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=sql_shape_only;Username=unused")
            .AddInterceptors(interceptor).Options);
        var reader = new EfDictionaryLookupService(db, new CurrentUser());
        var method = typeof(EfDictionaryLookupService).GetMethod("GetReferenceCandidateIds",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var query = Assert.IsAssignableFrom<IQueryable<Guid>>(method.Invoke(reader,
            [Guid.NewGuid(), Guid.NewGuid(), "going"]));
        var sql = query.ToQueryString();
        Assert.Contains("sense_translations", sql);
        Assert.Contains("word_forms", sql);
        Assert.Contains("UNION", sql);
        Assert.Equal(0, interceptor.OpenAttempts);
    }

    private sealed class NoConnection : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
    {
        public int OpenAttempts { get; private set; }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult ConnectionOpening(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result)
        {
            OpenAttempts++;
            throw new InvalidOperationException("SQL verification must not open a database connection.");
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> ConnectionOpeningAsync(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            OpenAttempts++;
            throw new InvalidOperationException("SQL verification must not open a database connection.");
        }
    }

    private static DictionaryResolutionService Service(IDictionaryResolutionStore store) =>
        new(store, new Clock(), new(256, "de-verb-v1"));

    private static LexiLoopDbContext Database() => new(new DbContextOptionsBuilder<LexiLoopDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<Data> Seed(LexiLoopDbContext db)
    {
        var german = new Language("de", "German");
        var english = new Language("en", "English");
        var french = new Language("fr", "French");
        var verb = new PartOfSpeech("Verb", "verb", 1);
        var target = new Word("go", english.Id);
        var targetLexeme = target.AddLexeme(verb.Id);
        targetLexeme.AddForm("present_participle", "going");
        var word = new Word("gehen", german.Id);
        var lexeme = word.AddLexeme(verb.Id);
        lexeme.AddForm("preterite", "ging");
        var sense = lexeme.AddSense(definitionText: "sich bewegen");
        sense.AddTranslation(english.Id, "go", target, targetLexeme);
        sense.AddTranslation(english.Id, "walk");
        lexeme.AddSense().AddTranslation(french.Id, "aller");
        targetLexeme.AddSense().AddTranslation(german.Id, "gehen");
        lexeme.AddLexicalRelation("synonym", german.Id, "laufen", sense);
        lexeme.AddLexicalRelation("synonym", english.Id, "walk", sense);
        db.Languages.AddRange(german, english, french);
        db.PartsOfSpeech.Add(verb);
        db.Words.AddRange(word, target);
        await db.SaveChangesAsync();
        return new(german, english, french, verb, lexeme, target);
    }

    private sealed record Data(Language German, Language English, Language French,
        PartOfSpeech Verb, WordLexeme Lexeme, Word Target);

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime UtcNow => Now;
    }

    private sealed class CurrentUser : ICurrentUserService
    {
        public Guid UserId => Guid.Parse("44444444-4444-4444-4444-444444444444");
    }

    private sealed class FakeStore(IReadOnlyList<DictionaryResolutionMatchDto> matches, Exception? failure = null)
        : IDictionaryResolutionStore
    {
        public int Calls { get; private set; }
        public DictionaryResolutionQuery? Last { get; private set; }

        public Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(
            DictionaryResolutionQuery query, CancellationToken cancellationToken = default)
        {
            Calls++;
            Last = query;
            return failure is null ? Task.FromResult(matches) : Task.FromException<IReadOnlyList<DictionaryResolutionMatchDto>>(failure);
        }
    }
}
