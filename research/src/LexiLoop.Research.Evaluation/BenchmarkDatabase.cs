using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace LexiLoop.Research.Evaluation;

public sealed record BenchmarkDatabaseTarget(int Port, string DataDirectory)
{
    public static BenchmarkDatabaseTarget Legacy { get; } = new(55479,
        Path.Combine(Path.GetTempPath(), "lexiloop-flow-pg-20261124", "cluster"));
    public void Validate()
    {
        var directory = Path.GetFullPath(DataDirectory);
        var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var relative = Path.GetRelativePath(temp, directory).Replace('\\', '/');
        if (Port is < 55479 or > 55579 || !Path.IsPathFullyQualified(DataDirectory)
            || !directory.StartsWith(temp, StringComparison.OrdinalIgnoreCase)
            || !relative.EndsWith("/cluster", StringComparison.Ordinal) || relative.Count(c => c == '/') != 1
            || !(relative.StartsWith("lexiloop-benchmark-", StringComparison.Ordinal)
                || relative == "lexiloop-flow-pg-20261124/cluster"))
            throw new BenchmarkException("invalid_disposable_target");
    }
}
public sealed record BenchmarkDatabaseInstance(string DatabaseName, string ConnectionString)
{
    public DbContextOptions<LexiLoopDbContext> Options => new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(ConnectionString).Options;
}

public static class BenchmarkDatabase
{
    public static async Task<(BenchmarkDatabaseInstance Database, BenchmarkState State)> CreateAsync(
        BenchmarkSnapshot snapshot, string trialId, CancellationToken token, BenchmarkDatabaseTarget? server = null)
    {
        BenchmarkValidation.Answer(snapshot.InitialData);
        server ??= BenchmarkDatabaseTarget.Legacy; server.Validate();
        var settings = new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = server.Port,
            Username = "lexiloop_test", Database = "postgres", Pooling = false, Timeout = 5, CommandTimeout = 30 };
        await using var connection = new NpgsqlConnection(settings.ConnectionString); await connection.OpenAsync(token);
        await using var verify = new NpgsqlCommand("select current_user, inet_server_port(), current_setting('data_directory')", connection);
        await using (var reader = await verify.ExecuteReaderAsync(token))
            if (!await reader.ReadAsync(token) || reader.GetString(0) != "lexiloop_test" || reader.GetInt32(1) != server.Port
                || !string.Equals(Path.GetFullPath(reader.GetString(2)), Path.GetFullPath(server.DataDirectory), StringComparison.OrdinalIgnoreCase))
                throw new BenchmarkException("disposable_identity_mismatch");
        var name = "lexiloop_benchmark_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand("CREATE DATABASE \"" + name + "\"", connection)) await create.ExecuteNonQueryAsync(token);
        settings.Database = name; var target = new BenchmarkDatabaseInstance(name, settings.ConnectionString);
        await using var db = new LexiLoopDbContext(target.Options);
        await db.GetService<IMigrator>().MigrateAsync(cancellationToken: token);
        var migrations = (await db.Database.GetAppliedMigrationsAsync(token)).ToArray();
        if ((await db.Database.GetPendingMigrationsAsync(token)).Any()) throw new BenchmarkException("pending_snapshot_migrations");
        if (await db.Words.AnyAsync(token) || await db.Users.AnyAsync(token)) throw new BenchmarkException("snapshot_not_empty");
        await SeedAsync(db, snapshot.InitialData, token);
        if (await db.UserMeanings.AnyAsync(token) || await db.Users.AnyAsync(token)) throw new BenchmarkException("personal_rows_created");
        return (target, new(trialId, snapshot.Id, target.DatabaseName, migrations, snapshot.InitialData));
    }

    private static async Task SeedAsync(LexiLoopDbContext db, BenchmarkAnswer data, CancellationToken token)
    {
        if (data.Owners.Count == 0) return;
        var de = await db.Languages.Where(l => l.Code == "de").Select(l => l.Id).SingleAsync(token);
        var en = await db.Languages.Where(l => l.Code == "en").Select(l => l.Id).SingleAsync(token);
        var verb = await db.PartsOfSpeech.Where(p => p.Code == "verb").Select(p => p.Id).SingleAsync(token);
        var source = new DictionarySource("Comparative research snapshot", DictionarySourceKind.Dataset,
            "research-comparative-v1", attribution: "Isolated benchmark input; not production seed or gold certification.");
        db.DictionarySources.Add(source);
        var words = new Dictionary<string, Word>(StringComparer.Ordinal);
        foreach (var owner in data.Owners)
        {
            if (!words.TryGetValue(owner.Lemma, out var word))
            { words.Add(owner.Lemma, word = new(owner.Lemma, de)); db.Words.Add(word); }
            var identity = new DictionaryAiLexicalIdentity(DictionaryAiLexicalIdentity.Profile, owner.Variant);
            var lexeme = word.AddLexeme(verb,
                lexemeKey: $"ai2:{word.Id:N}:{verb:N}:word:{identity.ProfileVersion}:{identity.VariantCode}",
                featuresJson: JsonSerializer.Serialize(new { lexiloopIdentity = identity }, BenchmarkProtocol.Json), sourceId: source.Id);
            foreach (var f in owner.Forms)
                lexeme.AddForm(f.Type, f.Text, f.Tense, f.Mood, f.Person, f.Number, sourceId: source.Id);
            foreach (var s in owner.Senses)
            {
                var sense = lexeme.AddSense(de, s.SourceDefinition, senseKey: "research-" + Guid.NewGuid().ToString("N"), sourceId: source.Id);
                foreach (var t in s.Translations)
                {
                    var translation = sense.AddTranslation(en, t.Text, sourceId: source.Id);
                    if (t.Definition is not null) translation.CompleteMissingReferenceDefinition(t.Definition, source.Id, DateTime.UtcNow);
                }
                if (s.Translations.Count > 0 && s.Translations.All(t => t.Definition is not null))
                    db.DictionaryComponentStates.Add(new(lexeme, DictionaryComponentType.SenseDefinitions,
                        DictionaryComponentCoverageStatus.Complete, DictionaryComponentReviewStatus.AiReviewed,
                        "translation-definition-v1", sense, en, reviewedRevision: 1,
                        lastReviewSourceId: source.Id, lastReviewedAtUtc: DateTime.UtcNow));
            }
        }
        await db.SaveChangesAsync(token);
    }

    public static async Task<BenchmarkAnswer> ProjectAsync(LexiLoopDbContext db,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, BenchmarkCase test, CancellationToken token)
    {
        var ids = matches.Select(m => m.Lexeme.Id).Distinct().ToArray();
        var metadata = await db.WordLexemes.Where(l => ids.Contains(l.Id))
            .Select(l => new { l.Id, l.FeaturesJson }).ToDictionaryAsync(l => l.Id, token);
        var owners = new List<BenchmarkOwner>();
        foreach (var group in matches.GroupBy(m => m.Lexeme.Id))
        {
            var m = group.First(); var variant = "unspecified";
            if (metadata[m.Lexeme.Id].FeaturesJson is { } json)
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("lexiloopIdentity", out var identity)
                    && identity.TryGetProperty("variantCode", out var code)) variant = code.GetString()!;
            }
            // Legacy unknown identity is observable; never invent a variant for scoring.
            if (variant == "unspecified") variant = "unknown";
            var forms = m.Lexeme.Forms.Where(f => f.FormType == "infinitive"
                || test.QueryLanguage == "de" && BenchmarkProtocol.Normalize(f.FormText) == BenchmarkProtocol.Normalize(test.Query))
                .Select(f => new BenchmarkForm(f.FormText, f.FormType, f.Mood, f.Tense, f.GrammaticalPerson, f.GrammaticalNumber)).ToArray();
            owners.Add(new(m.Word.Text, variant, m.Lexeme.PartOfSpeechCode ?? "unknown",
                m.Lexeme.Senses.Select(s => new BenchmarkSense(null, s.Translations
                    .Select(t => new BenchmarkTranslation(t.TranslationText, t.ReferenceDefinition?.Text)).ToArray())).ToArray(), forms));
        }
        return new(owners);
    }
}
