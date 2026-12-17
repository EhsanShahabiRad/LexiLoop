using System.Diagnostics;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Research.Evaluation;

public sealed record ReadOnlyCalibrationApproval(Guid Id, string Host, int Port, string Database,
    string Username, DateTime ExpiresAtUtc, bool AllowReadOnly)
{
    public void Validate(DateTime now)
    {
        if (Id == Guid.Empty || !AllowReadOnly || ExpiresAtUtc.Kind != DateTimeKind.Utc || ExpiresAtUtc <= now
            || ExpiresAtUtc > now.AddHours(4) || string.IsNullOrWhiteSpace(Database) || string.IsNullOrWhiteSpace(Username)
            || Host is not ("localhost" or "127.0.0.1") || Port is < 1 or > 65535)
            throw new BenchmarkException("readonly_calibration_approval_required");
    }
    public NpgsqlConnectionStringBuilder Settings(string connectionString)
    {
        Validate(DateTime.UtcNow);
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        if (settings.Host != Host || settings.Port != Port || settings.Database != Database || settings.Username != Username)
            throw new BenchmarkException("readonly_target_mismatch");
        settings.Pooling = false; settings.Multiplexing = false; settings.Enlist = false;
        settings.Timeout = 5; settings.CommandTimeout = 30; settings.ApplicationName = "LexiLoop-Test04A-ReadOnlyCalibration";
        settings.Options = "-c default_transaction_read_only=on";
        return settings;
    }
}
public sealed record CalibrationShape(string Lemma, int FormCount, int GrammarProfileCount, int MatchedForms);
public sealed record CalibrationObservation(int Order, bool Warmup, string QueryType, string Query,
    double DurationMs, bool Success, CalibrationShape? Shape, string? Failure);
public sealed record CalibrationStatistics(int Successful, int Failed, double? MeanMs, double? MedianMs,
    double? P95Ms, double? MinimumMs, double? MaximumMs, double? StandardDeviationMs);
public sealed record TranslationCalibration(string Version, DateTime FrozenAtUtc, object Target,
    string SelectedLemma, string InflectedQuery, string SelectionReason, double? FixedDatabaseMs,
    IReadOnlyList<CalibrationObservation> Measurements, CalibrationStatistics Infinitive,
    CalibrationStatistics InflectedForm, CalibrationStatistics Combined, bool Valid, string Boundary);

public static class TranslationOnlyCalibration
{
    public static CalibrationStatistics Statistics(IEnumerable<CalibrationObservation> rows)
    {
        var all = rows.ToArray(); var values = all.Where(x => x.Success).Select(x => x.DurationMs).Order().ToArray();
        if (values.Length == 0) return new(0, all.Length, null, null, null, null, null, null);
        var mean = values.Average(); var median = (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        return new(values.Length, all.Length - values.Length, mean, median, values[(int)Math.Ceiling(values.Length * .95) - 1],
            values[0], values[^1], values.Length > 1 ? Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / (values.Length - 1)) : null);
    }
    public static async Task<IReadOnlyList<CalibrationObservation>> MeasureAsync(string lemma, string form,
        Func<string, CancellationToken, Task<CalibrationShape>> retrieve, Func<CalibrationObservation, Task> save,
        CancellationToken token)
    {
        var rows = new List<CalibrationObservation>();
        var schedule = Enumerable.Repeat(("lemma", lemma, true), 5).Concat(Enumerable.Repeat(("form", form, true), 5))
            .Concat(Enumerable.Range(0, 50).SelectMany(_ => new[] { ("lemma", lemma, false), ("form", form, false) }));
        foreach (var (kind, query, warmup) in schedule)
        {
            token.ThrowIfCancellationRequested(); var watch = Stopwatch.StartNew(); CalibrationShape? shape = null; string? failure = null;
            try
            {
                shape = await retrieve(query, token);
                if (shape.Lemma != lemma || shape.FormCount == 0 || shape.GrammarProfileCount == 0 || kind == "form" && shape.MatchedForms == 0)
                    failure = "incomplete_calibration_retrieval";
            }
            catch (Exception e) when (e is not OperationCanceledException) { failure = e.GetType().Name; }
            watch.Stop();
            var row = new CalibrationObservation(rows.Count + 1, warmup, kind, query, watch.Elapsed.TotalMilliseconds, failure is null, shape, failure);
            rows.Add(row); await save(row); // Checkpoint IO is outside the retrieval timer.
        }
        return rows;
    }
    public static async Task<TranslationCalibration> RunAsync(string privateConnectionString,
        ReadOnlyCalibrationApproval approval, IReadOnlyList<string> excludedLemmas, TranslationOnlyStore store, CancellationToken token)
    {
        var settings = approval.Settings(privateConnectionString); // Authorization checked before connecting.
        await using var connection = new NpgsqlConnection(settings.ConnectionString); await connection.OpenAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, token);
        await using (var guard = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction)) await guard.ExecuteNonQueryAsync(token);
        await using (var verify = new NpgsqlCommand("SELECT current_database(),current_user,inet_server_port(),current_setting('transaction_read_only')", connection, transaction))
        await using (var reader = await verify.ExecuteReaderAsync(token))
            if (!await reader.ReadAsync(token) || reader.GetString(0) != approval.Database || reader.GetString(1) != approval.Username
                || reader.GetInt32(2) != approval.Port || reader.GetString(3) != "on") throw new BenchmarkException("readonly_database_identity_mismatch");
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(connection).Options;
        await using var db = new LexiLoopDbContext(options); await db.Database.UseTransactionAsync(transaction, token);
        var german = await db.Languages.AsNoTracking().Where(l => l.Code == "de").Select(l => l.Id).SingleAsync(token);
        var verb = await db.PartsOfSpeech.AsNoTracking().Where(p => p.Code == "verb").Select(p => p.Id).SingleAsync(token);
        var excludedSearch = excludedLemmas.Select(LexiLoop.Domain.Models.Dictionary.Word.NormalizeSearch).Distinct().ToArray();
        var candidates = await db.WordLexemes.AsNoTracking().Where(l => l.Word.LanguageId == german
            && l.PartOfSpeechId == verb && !excludedSearch.Contains(l.Word.SearchText)
            && l.GrammarProfiles.Any() && l.Forms.Any(f => f.FormText != l.Word.Text
                && f.Mood != null && f.Tense != null && f.GrammaticalPerson != null))
            .OrderBy(l => l.Word.Text == "gehen" ? 0 : l.Word.Text == "machen" ? 1 : 2).ThenBy(l => l.Word.Text).ThenBy(l => l.Id)
            .Select(l => new { l.Id, Lemma = l.Word.Text, Form = l.Forms.Where(f => f.FormText != l.Word.Text
                && f.Mood != null && f.Tense != null && f.GrammaticalPerson != null)
                .OrderBy(f => f.FormText.Length).ThenBy(f => f.FormText).Select(f => f.FormText).First() }).Take(10).ToArrayAsync(token);
        if (candidates.Length == 0) throw new BenchmarkException("no_existing_calibration_verb");
        var selected = candidates[0]; var lookup = new EfDictionaryLookupService(db, new NoPersonalUser());
        var rows = await MeasureAsync(selected.Lemma, selected.Form, async (query, ct) =>
        {
            approval.Validate(DateTime.UtcNow);
            var result = await lookup.LookupAsync(new("de", "en", query), ct);
            var match = result.Matches.SingleOrDefault(m => m.Lexeme.Id == selected.Id)
                ?? throw new BenchmarkException("calibration_owner_not_retrieved");
            return new(match.Word.Text, match.Lexeme.Forms.Count, match.Lexeme.GrammarProfiles.Count, match.MatchedFormIds.Count);
        }, row => store.SaveAsync($"calibration-{row.Order:000}.json", row), token);
        var measured = rows.Where(x => !x.Warmup).ToArray(); var combined = Statistics(measured);
        var infinitive = Statistics(measured.Where(x => x.QueryType == "lemma")); var inflected = Statistics(measured.Where(x => x.QueryType == "form"));
        var valid = measured.Length == 100 && infinitive.Successful > 0 && inflected.Successful > 0;
        var calibration = new TranslationCalibration("lexiloop-database-retrieval-calibration-v1", DateTime.UtcNow,
            new { approval.Host, approval.Port, approval.Database, approval.Username, approvalId = approval.Id, transactionReadOnly = true },
            selected.Lemma, selected.Form, "Existing German verb with forms and grammar profiles;prefer gehen,then machen;experimental lemmas excluded.",
            valid ? combined.MedianMs : null, rows, infinitive, inflected, combined, valid,
            "Actual EfDictionaryLookupService.LookupAsync with forms and grammar profiles;no application result cache;AsNoTracking;one open unpooled connection and read-only repeatable-read transaction;server/OS caches warmed,not cleared;selection,connection,transaction and checkpoint IO excluded. Sample standard deviation (n-1). Single-verb retrieval proxy only.");
        await store.SaveAsync("database-retrieval-calibration.json", calibration);
        await transaction.RollbackAsync(token); return calibration;
    }
    private sealed class NoPersonalUser : ICurrentUserService
    {
        public Guid UserId => throw new BenchmarkException("personal_user_access_forbidden");
    }
}
