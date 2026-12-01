using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryPersistenceTests
{
    [DictionaryPostgresFact]
    public async Task OperationalRowsCommitWithoutCanonicalOrPersonalWritesAndEnforceSameOperationOwnership()
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await using var db = database.Open();
        var now = DateTime.UtcNow;
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var root = new DictionaryQueryOperation("go", english, german, english, Guid.NewGuid(), "{}", now, now);
        var page = new DictionaryQueryPage(root.Id, 1, now);
        var candidate = new DictionaryQueryCandidate(root.Id, page.Id, 1, "candidate_1", "gehen", "verb",
            LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", now);
        var job = new DictionaryQueryJob(root.Id, DictionaryQueryJobPurpose.Discovery, DictionaryAiStage.QueryResolution,
            "lexiloop-ai-query-discovery-page-v3", page.Id, null, null, now);
        var count = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.InputCount,
            1, null, null, 0, 0, "configured-model", "verified-rate-policy", now);
        count.Dispatch(now);
        count.SettleCount(100, now);
        var generation = new DictionaryQueryAttempt(root.Id, job.Id, DictionaryQueryRequestKind.Generation,
            1, count.Id, 100, 200, 0.01m, "configured-model", "verified-rate-policy", now);
        generation.Dispatch(now);
        generation.MarkUnknown("unknown_billing");
        root.Close(now, "unknown_billing", true);
        db.AddRange(root, page, candidate, job, count, generation);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var read = await db.DictionaryQueryOperations.SingleAsync();
        Assert.Equal(DictionaryQueryExecutionState.Suspended, read.ExecutionState);
        Assert.Equal(2, await db.DictionaryQueryAttempts.CountAsync());
        Assert.Equal(0.01m, (await db.DictionaryQueryAttempts.SingleAsync(item => item.RequestKind == DictionaryQueryRequestKind.Generation)).ReservedUsd);
        Assert.Empty(await db.Words.ToArrayAsync());
        Assert.Empty(await db.UserMeanings.ToArrayAsync());
        var foreign = new DictionaryQueryOperation("go", english, german, english, Guid.NewGuid(), "{}", now, now);
        foreign.Close(now);
        db.DictionaryQueryOperations.Add(foreign);
        await db.SaveChangesAsync();
        var invalid = new DictionaryQueryCandidate(foreign.Id, page.Id, 1, "candidate_1", "gehen", "verb",
            LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", now);
        db.DictionaryQueryCandidates.Add(invalid);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.IsType<PostgresException>(error.InnerException);
    }

    [DictionaryPostgresFact]
    public async Task R2RowBoundsExpandWithoutRelabelingHistoricalRoots()
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await using var db = database.Open();
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var now = DateTime.UtcNow;
        var root = new DictionaryQueryOperation("go", english, german, english, Guid.NewGuid(), "{}", now, now);
        db.DictionaryQueryOperations.Add(root);
        var page = new DictionaryQueryPage(root.Id, 16, now);
        db.DictionaryQueryPages.Add(page);
        db.DictionaryQueryCandidates.Add(new(root.Id, page.Id, 64, "candidate_1", "gehen", "verb",
            LexicalEntryKind.Word, "de-verb-lexical-identity-v1", "simple", now));
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("UPDATE dictionary_query_operations SET next_page_number=17");
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET limits_version='lexiloop-ai-query-operation-limits-v3', expires_at_utc=requested_at_utc+interval '900 seconds'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dictionary_query_operations SET limits_version='lexiloop-ai-query-operation-limits-v3', expires_at_utc=requested_at_utc+interval '900 seconds', next_page_number=5");
        var legacy = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE dictionary_query_operations SET next_page_number=6"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, legacy.SqlState);
        Assert.Equal(1, await db.DictionaryQueryCandidates.CountAsync());
    }

    [DictionaryPostgresTheory]
    [InlineData("UPDATE dictionary_query_operations SET next_page_number=18")]
    [InlineData("UPDATE dictionary_query_operations SET context_json='[]'::jsonb")]
    [InlineData("UPDATE dictionary_query_operations SET last_failure_code='raw exception text'")]
    [InlineData("UPDATE dictionary_query_operations SET execution_state='closed'")]
    [InlineData("UPDATE dictionary_query_operations SET expires_at_utc=expires_at_utc+interval '1 second'")]
    [InlineData("UPDATE dictionary_query_operations SET optional_completed_at_utc=created_at_utc")]
    [InlineData("UPDATE dictionary_query_operations SET next_discovery_review_at_utc=created_at_utc+interval '6 months'")]
    public async Task PostgreSqlRowChecksCannotBeBypassedByNullOrInvalidState(string statement)
    {
        var database = await DictionaryRuntimeTestDatabase.CreateAsync();
        await using var db = database.Open();
        var german = await db.Languages.Where(item => item.Code == "de").Select(item => item.Id).SingleAsync();
        var english = await db.Languages.Where(item => item.Code == "en").Select(item => item.Id).SingleAsync();
        var now = DateTime.UtcNow;
        db.DictionaryQueryOperations.Add(new("gehen", german, german, english, Guid.NewGuid(), "{}", now, now));
        await db.SaveChangesAsync();
        var exception = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(statement));
        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }
}
