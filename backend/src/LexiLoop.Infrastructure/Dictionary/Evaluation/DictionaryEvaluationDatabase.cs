using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryEvaluationSnapshot(string DatabaseName, string SchemaName,
    string SnapshotId, string CaseId, int Tables, int Lexemes, int Senses, int Translations);

public sealed class DictionaryEvaluationDatabase
{
    private readonly NpgsqlConnectionStringBuilder configuration;

    private DictionaryEvaluationDatabase(string database)
    {
        configuration = new()
        {
            Host = "127.0.0.1", Port = 55479, Username = "lexiloop_test", Database = database,
            Pooling = false, IncludeErrorDetail = false, Timeout = 5, CommandTimeout = 30
        };
    }

    public string DatabaseName => configuration.Database!;
    public string ConnectionString => configuration.ConnectionString;
    public DbContextOptions<LexiLoopDbContext> Options =>
        new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(ConnectionString).Options;

    public static async Task<DictionaryEvaluationDatabase> CreateAsync(CancellationToken token = default)
    {
        var result = new DictionaryEvaluationDatabase("postgres");
        await using var connection = new NpgsqlConnection(result.ConnectionString);
        await connection.OpenAsync(token);
        await using var verify = new NpgsqlCommand(
            "select current_user, inet_server_port(), current_setting('data_directory')", connection);
        await using (var reader = await verify.ExecuteReaderAsync(token))
        {
            if (!await reader.ReadAsync(token) || reader.GetString(0) != "lexiloop_test"
                || reader.GetInt32(1) != 55479 || !reader.GetString(2).Replace('\\', '/')
                    .EndsWith("/lexiloop-flow-pg-20261124/cluster", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The approved disposable cluster identity was not verified.");
        }
        var database = "lexiloop_eval_" + Guid.NewGuid().ToString("N");
        await using var create = new NpgsqlCommand("CREATE DATABASE \"" + database + "\"", connection);
        await create.ExecuteNonQueryAsync(token);
        return new(database);
    }

    public async Task PrepareUnverifiedPilotAsync(CancellationToken token = default)
    {
        if (!DatabaseName.StartsWith("lexiloop_eval_", StringComparison.Ordinal)
            || configuration.SearchPath is not null)
            throw new InvalidOperationException("Only a fresh isolated database may host the unverified pilot.");
        await using var db = new LexiLoopDbContext(Options);
        await db.GetService<IMigrator>().MigrateAsync("20261128012850_ExtendDictionaryQueryLifecycle", token);
        var state = await DescribeAsync("unverified", "empty", token);
        if (state.Tables != 28 || state.Lexemes != 0 || state.Senses != 0 || state.Translations != 0
            || await PersonalRowsAsync(token) != 0)
            throw new InvalidOperationException("The unverified pilot must start with an empty 28-table disposable database.");
    }

    public Task<DictionaryEvaluationDatabase> CreateSnapshotAsync(DictionaryEvaluationReference reference,
        DictionaryEvaluationCase test, string snapshot, DateTime utcNow, CancellationToken token = default) =>
        CreateSnapshotCoreAsync(reference, test, snapshot, utcNow, "20261126095022_AddDictionaryCorrectionCapture", 22, token);

    public Task<DictionaryEvaluationDatabase> CreateQuerySnapshotAsync(DictionaryEvaluationReference reference,
        DictionaryEvaluationCase test, string snapshot, DateTime utcNow, CancellationToken token = default) =>
        CreateSnapshotCoreAsync(reference, test, snapshot, utcNow, "20261128012850_ExtendDictionaryQueryLifecycle", 28, token);

    private async Task<DictionaryEvaluationDatabase> CreateSnapshotCoreAsync(DictionaryEvaluationReference reference,
        DictionaryEvaluationCase test, string snapshot, DateTime utcNow, string migration, int expectedTables, CancellationToken token)
    {
        if (test.Request is null || !test.SnapshotIds.Contains(snapshot)
            || !DictionaryEvaluationReferences.SnapshotIds.Contains(snapshot)
            || !DatabaseName.StartsWith("lexiloop_eval_", StringComparison.Ordinal))
            throw new InvalidOperationException("The snapshot must belong to the frozen isolated plan.");
        var schema = "eval_" + test.Id.ToLowerInvariant() + "_" + snapshot + "_" + Guid.NewGuid().ToString("N")[..8];
        if (schema.Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '_')))
            throw new InvalidOperationException("The snapshot schema name is invalid.");
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync(token);
            await using var create = new NpgsqlCommand("CREATE SCHEMA \"" + schema + "\"", connection);
            await create.ExecuteNonQueryAsync(token);
        }
        var result = new DictionaryEvaluationDatabase(DatabaseName);
        result.configuration.SearchPath = schema;
        await using var db = new LexiLoopDbContext(result.Options);
        await db.GetService<IMigrator>().MigrateAsync(migration, token);
        if (snapshot != "cold") await SeedAsync(db, reference, test, snapshot, utcNow, token);
        var state = await result.DescribeAsync(test.Id, snapshot, token);
        if (state.Tables != expectedTables) throw new InvalidOperationException("The synthetic schema does not match its versioned snapshot contract.");
        return result;
    }

    public async Task<DictionaryEvaluationSnapshot> DescribeAsync(string caseId, string snapshot, CancellationToken token)
    {
        await using var db = new LexiLoopDbContext(Options);
        var tables = await db.Database.SqlQueryRaw<int>(
            """SELECT count(*)::integer AS "Value" FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE' AND table_name <> '__EFMigrationsHistory'""")
            .SingleAsync(token);
        return new(DatabaseName, configuration.SearchPath!, snapshot, caseId, tables,
            await db.WordLexemes.CountAsync(token), await db.WordSenses.CountAsync(token),
            await db.SenseTranslations.CountAsync(token));
    }

    public async Task<int> PersonalRowsAsync(CancellationToken token)
    {
        await using var db = new LexiLoopDbContext(Options);
        var result = await db.Database.SqlQueryRaw<long>(
            """SELECT (SELECT count(*) FROM users) + (SELECT count(*) FROM user_language_pairs) + (SELECT count(*) FROM user_meanings) + (SELECT count(*) FROM collections) + (SELECT count(*) FROM collection_items) AS "Value" """).SingleAsync(token);
        return checked((int)result);
    }

    private static async Task SeedAsync(LexiLoopDbContext db, DictionaryEvaluationReference reference,
        DictionaryEvaluationCase test, string snapshot, DateTime now, CancellationToken token)
    {
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync(token);
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync(token);
        var verb = await db.PartsOfSpeech.Where(item => item.Code == "verb").Select(item => item.Id).SingleAsync(token);
        var source = new DictionarySource("Isolated frozen evaluation reference", DictionarySourceKind.Dataset,
            reference.BaselineId, attribution: "Synthetic evaluation only; source-backed machine reference, not human gold.");
        db.DictionarySources.Add(source);
        var words = new Dictionary<string, Word>(StringComparer.Ordinal);
        var englishWords = new Dictionary<string, WordLexeme>(StringComparer.Ordinal);
        foreach (var id in test.RequiredLexemes)
        {
            if (snapshot == "preloaded_mixed_homograph" && id != test.RequiredLexemes[0]) continue;
            var expected = reference.Lexemes.Single(item => item.Id == id);
            if (!words.TryGetValue(expected.Lemma, out var word))
                words.Add(expected.Lemma, word = new(expected.Lemma, german));
            var identity = new DictionaryAiLexicalIdentity("de-verb-lexical-identity-v1", expected.VariantCode);
            var key = $"ai2:{word.Id:N}:{verb:N}:word:{identity.ProfileVersion}:{identity.VariantCode}";
            var owner = word.AddLexeme(verb, lexemeKey: key,
                featuresJson: JsonSerializer.Serialize(new { lexiloopIdentity = identity }, DictionaryEvaluationReferences.Json),
                sourceId: source.Id);
            foreach (var form in expected.AtomicForms)
                owner.AddForm(form.FormType, form.FormText, form.Tense, form.Mood, form.Person, form.Number, sourceId: source.Id);
            var selected = snapshot == "preloaded_missing_core" ? []
                : snapshot == "preloaded_missing_common_sense" ? expected.Senses.SkipLast(1).ToArray()
                : expected.Senses.ToArray();
            if (snapshot == "preloaded_missing_common_sense" && selected.Length == 0)
                throw new InvalidOperationException("This missing-common-sense snapshot requires a source-backed multi-sense owner.");
            var senseMap = new Dictionary<string, WordSense>(StringComparer.Ordinal);
            foreach (var value in selected)
            {
                var sense = owner.AddSense(german, value.Definition, senseKey: value.Id, sourceId: source.Id);
                senseMap.Add(value.Id, sense);
                var queryBase = EnglishBase(test.Request!.Text);
                var translation = value.EnglishAliases.FirstOrDefault(alias => alias == queryBase) ?? value.EnglishAliases[0];
                WordLexeme? target = null;
                if (!translation.Any(char.IsWhiteSpace))
                {
                    if (!englishWords.TryGetValue(translation, out target))
                    {
                        var targetWord = new Word(translation, english);
                        target = targetWord.AddLexeme(verb, sourceId: source.Id);
                        englishWords.Add(translation, target);
                        foreach (var form in EnglishForms(translation))
                            target.AddForm("inflected", form, sourceId: source.Id);
                    }
                }
                sense.AddTranslation(english, translation, target?.Word, target, sourceId: source.Id);
            }
            if (snapshot != "preloaded_missing_core")
            {
                var grammar = expected.Grammar with
                {
                    SenseValency = selected.Select(item => item.Valency with
                    {
                        SenseRef = senseMap[item.Id].Id.ToString()
                    }).ToArray()
                };
                owner.AddGrammarProfile("verb", featuresJson: JsonSerializer.Serialize(new
                {
                    schemaVersion = DictionaryAiGrammarContract.SchemaVersion,
                    profile = grammar,
                    contributions = Array.Empty<object>()
                }, DictionaryEvaluationReferences.Json), sourceId: source.Id);
                foreach (var ipa in expected.Ipa)
                    owner.AddPronunciation(expected.Lemma, german, ipa: ipa, sourceId: source.Id);
                foreach (var value in selected)
                {
                    foreach (var text in value.Synonyms)
                        owner.AddLexicalRelation("synonym", german, text, senseMap[value.Id], sourceId: source.Id);
                    foreach (var text in value.Antonyms)
                        owner.AddLexicalRelation("antonym", german, text, senseMap[value.Id], sourceId: source.Id);
                    owner.AddComponentState(DictionaryComponentType.LexicalRelations,
                        DictionaryComponentCoverageStatus.Complete, DictionaryComponentReviewStatus.Unreviewed,
                        "de-verb-v1", senseMap[value.Id]);
                }
            }
            var review = snapshot == "preloaded_blocked" ? DictionaryComponentReviewStatus.NeedsReview
                : snapshot is "preloaded_assessment_due" or "preloaded_assessment_fresh"
                    ? DictionaryComponentReviewStatus.AiReviewed : DictionaryComponentReviewStatus.Unreviewed;
            var assessed = review == DictionaryComponentReviewStatus.AiReviewed;
            var reviewedAt = snapshot == "preloaded_assessment_due" ? now.AddMonths(-7) : now.AddDays(-1);
            var nextReview = reviewedAt.AddMonths(6);
            owner.AddComponentState(DictionaryComponentType.SenseInventory,
                snapshot == "preloaded_missing_core" ? DictionaryComponentCoverageStatus.Missing : DictionaryComponentCoverageStatus.Complete,
                review, "de-verb-v1", reviewedRevision: assessed ? 1 : null,
                lastReviewSourceId: assessed ? source.Id : null, lastReviewedAtUtc: assessed ? reviewedAt : null,
                nextReviewAtUtc: assessed ? nextReview : null);
            foreach (var sense in senseMap.Values)
                owner.AddComponentState(DictionaryComponentType.Translations, DictionaryComponentCoverageStatus.Complete,
                    review, "de-verb-v1", sense, english, reviewedRevision: assessed ? 1 : null,
                    lastReviewSourceId: assessed ? source.Id : null, lastReviewedAtUtc: assessed ? reviewedAt : null,
                    nextReviewAtUtc: assessed ? nextReview : null);
        }
        db.Words.AddRange(words.Values);
        db.Words.AddRange(englishWords.Values.Select(item => item.Word));
        await db.SaveChangesAsync(token);
    }

    private static string EnglishBase(string text) => text switch
    {
        "going" or "went" => "go", "helped" => "help", "gave" => "give", "taken" => "take", _ => text
    };

    private static IEnumerable<string> EnglishForms(string lemma) => lemma switch
    {
        "go" => ["goes", "going", "went", "gone"], "walk" => ["walks", "walking", "walked"],
        "help" => ["helps", "helping", "helped"], "give" => ["gives", "giving", "gave", "given"],
        "take" => ["takes", "taking", "took", "taken"], "remember" => ["remembers", "remembering", "remembered"],
        "call" => ["calls", "calling", "called"], _ => []
    };
}

