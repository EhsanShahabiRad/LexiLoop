using System.Data.Common;
using System.Reflection;
using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Npgsql;
using static LexiLoop.Infrastructure.Tests.DictionaryCorrectionReviewTests;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OriginalReviewTemporaryFactAttribute : FactAttribute
{
    public OriginalReviewTemporaryFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_REVIEW_TEMP_POSTGRES") != "1")
            Skip = "Requires original-local PostgreSQL opt-in; all writes use connection-local temporary tables.";
    }
}

public sealed class DictionaryCorrectionReviewTemporaryPostgresTests
{
    [OriginalReviewTemporaryFact]
    public async Task AllSixGroupsRequireExplicitApprovalAndApplyAtomicallyWithReceiptsAndFreshness()
    {
        foreach (var kind in new[] { "sense", "translation", "form", "grammar", "pronunciation", "relation" })
        {
            await using var f = await Fixture.CreateAsync();
            var (proposal, observation, target, after) = await f.Capture(kind);
            var original = await f.Canonical();
            var command = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 1, DictionaryCorrectionReviewAction.Edited,
                observation, Patch: Patch(kind, after, target));
            var edit = await f.Service.ExecuteAsync(command);
            Assert.Equal(original, await f.Canonical());
            Assert.Equal(edit, await f.Service.ExecuteAsync(command));
            await Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.ExecuteAsync(command with { Reason = "different" }));
            var approve = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId);
            var approved = await f.Service.ExecuteAsync(approve);
            Assert.Equal(original, await f.Canonical());
            Assert.Equal(approved, await f.Service.ExecuteAsync(approve));
            var apply = new DictionaryReviewCommand(Guid.NewGuid(), proposal, 3, DictionaryCorrectionReviewAction.Applied, DraftId: edit.DraftId);
            var receipt = await f.Service.ExecuteAsync(apply);
            Assert.Equal(4, receipt.ResultVersion);
            Assert.NotNull(receipt.AppliedAudit);
            Assert.NotEqual(original, await f.Canonical());
            Assert.Equal(receipt, await f.Service.ExecuteAsync(apply));
            await using var check = f.Open();
            Assert.Equal(DictionaryCorrectionStatus.Applied, (await check.DictionaryCorrectionProposals.SingleAsync()).Status);
            Assert.Single(await check.DictionaryCorrectionProposalRevisions.ToArrayAsync());
            Assert.Single(await check.DictionaryCorrectionReviewRevisions.ToArrayAsync());
            Assert.Equal(3, await check.DictionaryCorrectionReviewEvents.CountAsync());
            var source = Assert.Single(await check.DictionarySources.ToArrayAsync());
            Assert.Equal(DictionarySourceKind.Manual, source.Kind);
            if (kind == "translation")
            {
                var row = await check.SenseTranslations.SingleAsync();
                Assert.Null(row.TargetWordId); Assert.Null(row.TargetWordLexemeId);
                Assert.Equal("walk", row.SearchTranslationText);
            }
            if (kind == "pronunciation")
            {
                var row = await check.Pronunciations.SingleAsync();
                Assert.Null(row.AudioUrl); Assert.Null(row.AudioFormat);
            }
            if (kind == "relation")
            {
                var row = await check.LexicalRelations.SingleAsync();
                Assert.Null(row.TargetWordId); Assert.Null(row.TargetWordLexemeId); Assert.Null(row.TargetSenseId);
                Assert.Equal(LexicalRelationResolutionStatus.Unresolved, row.ResolutionStatus);
            }
            if (kind == "grammar")
            {
                using var metadata = JsonDocument.Parse((await check.WordGrammarProfiles.SingleAsync()).FeaturesJson!);
                Assert.Equal("retained", metadata.RootElement.GetProperty("customImported").GetString());
                Assert.Equal(2, metadata.RootElement.GetProperty("contributions").GetArrayLength());
                Assert.Equal("geht", metadata.RootElement.GetProperty("profile").GetProperty("principalParts")[0]
                    .GetProperty("values")[0].GetString());
            }
            var changed = await check.DictionaryComponentStates.Where(s => s.ContentRevision == 2).ToArrayAsync();
            Assert.NotEmpty(changed);
            Assert.All(changed, s => { Assert.Null(s.ReviewedRevision); Assert.Equal(DictionaryComponentCoverageStatus.Partial, s.CoverageStatus); });
            Assert.DoesNotContain(changed, s => s.ReviewStatus is DictionaryComponentReviewStatus.HumanVerified or DictionaryComponentReviewStatus.AiReviewed);
            Assert.Empty(await check.Users.ToArrayAsync());
            Assert.Empty(await check.UserMeanings.ToArrayAsync());
            Assert.Empty(await check.Collections.ToArrayAsync());
            Assert.Empty(await check.ExampleSentences.ToArrayAsync());
            var detail = await f.Service.ShowAsync(proposal);
            Assert.NotNull(detail);
            Assert.Equal(DictionaryCorrectionStatus.Applied, detail.Proposal.Status);
            Assert.NotNull(detail.Current);
            Assert.Equal(1, detail.Drafts.GetArrayLength());
            Assert.Equal(3, detail.History.GetArrayLength());
            Assert.Single(await f.Service.ListAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task EditInvalidatesApprovalDenialKeepsDraftAndStaleContextCannotOverwrite()
    {
        await using var f = await Fixture.CreateAsync();
        var (id, obs, target, after) = await f.Capture("sense");
        var original = await f.Canonical();
        var edit = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs, Patch: Patch("sense", after, target)));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId));
        var second = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 3, DictionaryCorrectionReviewAction.Edited, obs,
            Patch: Patch("sense", new ReviewSense("sich anders fortbewegen", "de", null, null, null), target)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 4,
            DictionaryCorrectionReviewAction.Applied, DraftId: second.DraftId)));
        var deny = new DictionaryReviewCommand(Guid.NewGuid(), id, 4, DictionaryCorrectionReviewAction.Denied, Reason: "Not accepted");
        Assert.Equal(await f.Service.ExecuteAsync(deny), await f.Service.ExecuteAsync(deny));
        Assert.Equal(original, await f.Canonical());
        await using (var check = f.Open())
        {
            var p = await check.DictionaryCorrectionProposals.SingleAsync();
            Assert.Equal(DictionaryCorrectionStatus.Denied, p.Status);
            Assert.Equal(second.DraftId, p.SelectedReviewRevisionId);
            Assert.Equal(2, await check.DictionaryCorrectionReviewRevisions.CountAsync());
            Assert.Empty(await check.DictionarySources.ToArrayAsync());
        }

        await using var g = await Fixture.CreateAsync();
        var (pId, oId, tId, patch) = await g.Capture("sense");
        var draft = await g.Service.ExecuteAsync(new(Guid.NewGuid(), pId, 1, DictionaryCorrectionReviewAction.Edited, oId, Patch: Patch("sense", patch, tId)));
        await g.Service.ExecuteAsync(new(Guid.NewGuid(), pId, 2, DictionaryCorrectionReviewAction.Approved, DraftId: draft.DraftId));
        await using (var change = g.Open())
            await change.WordSenses.Where(s => s.Id == tId).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsageNote, "Newer imported content"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => g.Service.ExecuteAsync(new(Guid.NewGuid(), pId, 3,
            DictionaryCorrectionReviewAction.Applied, DraftId: draft.DraftId)));
        await using var verify = g.Open();
        Assert.Equal("Newer imported content", (await verify.WordSenses.SingleAsync(s => s.Id == tId)).UsageNote);
        Assert.Equal(DictionaryCorrectionStatus.Stale, (await verify.DictionaryCorrectionProposals.SingleAsync()).Status);
        var stale = await verify.DictionaryCorrectionReviewEvents.OrderBy(x => x.ResultVersion).LastAsync();
        Assert.Equal(DictionaryCorrectionReviewAction.Stale, stale.Action);
        Assert.Equal(DictionaryCorrectionReviewerKind.System, stale.ActorKind);
        Assert.Null(stale.AppliedAudit);
        Assert.Empty(await verify.DictionarySources.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task InvalidMultiItemPatchAndInjectedWriteFailureLeaveNoPartialContentOrHistory()
    {
        await using var f = await Fixture.CreateAsync();
        var (id, obs, target, after) = await f.Capture("sense");
        var invalid = JsonSerializer.Serialize(new { schemaVersion = DictionaryCorrectionReviewPatch.Version,
            items = new[] {
                new { kind = "sense", targetId = target, after },
                new { kind = "sense", targetId = Guid.NewGuid(), after }
            } }, DictionaryCorrectionReviewPatch.Json);
        var original = await f.Canonical();
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1,
            DictionaryCorrectionReviewAction.Edited, obs, Patch: invalid)));
        await using (var check = f.Open()) Assert.Empty(await check.DictionaryCorrectionReviewRevisions.ToArrayAsync());
        var edit = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs, Patch: Patch("sense", after, target)));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId));
        f.Fault.FailWrite = true;
        var apply = new DictionaryReviewCommand(Guid.NewGuid(), id, 3, DictionaryCorrectionReviewAction.Applied, DraftId: edit.DraftId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.ExecuteAsync(apply));
        Assert.Equal(original, await f.Canonical());
        await using (var check = f.Open())
        {
            Assert.Empty(await check.DictionarySources.ToArrayAsync());
            Assert.Equal(2, await check.DictionaryCorrectionReviewEvents.CountAsync());
            Assert.Equal(DictionaryCorrectionStatus.Approved, (await check.DictionaryCorrectionProposals.SingleAsync()).Status);
        }
        f.Fault.UncertainCommit = true;
        var applied = await f.Service.ExecuteAsync(apply);
        Assert.NotNull(applied.AppliedAudit);
        Assert.Equal(applied, await f.Service.ExecuteAsync(apply));
        await using var verify = f.Open();
        Assert.Equal(3, await verify.DictionaryCorrectionReviewEvents.CountAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task DependentPronunciationsCollisionsAndMissingStateAreHandledWithoutDeletingRows()
    {
        await using var f = await Fixture.CreateAsync();
        var (id, obs, form, after) = await f.Capture("form", extraRows: true, omitComponents: true);
        var original = await f.Canonical();
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1,
            DictionaryCorrectionReviewAction.Edited, obs, Patch: Patch("form", after, form))));
        Assert.Equal(original, await f.Canonical());
        var input = JsonSerializer.Serialize(new
        {
            schemaVersion = DictionaryCorrectionReviewPatch.Version,
            items = new object[]
            {
                new { kind = "pronunciation", targetId = f.LinkedPronunciationId,
                    after = new ReviewPronunciation("geht", "[ɡeːt]", null, null) },
                new { kind = "form", targetId = form, after }
            }
        }, DictionaryCorrectionReviewPatch.Json);
        var edit = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs, Patch: input));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 3, DictionaryCorrectionReviewAction.Applied, DraftId: edit.DraftId));
        await using (var check = f.Open())
        {
            var p = await check.Pronunciations.SingleAsync(p => p.Id == f.LinkedPronunciationId);
            Assert.Equal("geht", p.Text);
            Assert.Equal(form, p.WordFormId);
            Assert.Null(p.AudioUrl);
            Assert.Equal("geht", (await check.WordForms.SingleAsync()).SearchText);
            Assert.Equal(2, await check.DictionaryComponentStates.CountAsync());
            Assert.All(await check.DictionaryComponentStates.ToArrayAsync(), s => Assert.Equal(2, s.ContentRevision));
        }

        await using var g = await Fixture.CreateAsync();
        var (pId, oId, translation, _) = await g.Capture("translation", extraRows: true);
        var before = await g.Canonical();
        await Assert.ThrowsAsync<ArgumentException>(() => g.Service.ExecuteAsync(new(Guid.NewGuid(), pId, 1,
            DictionaryCorrectionReviewAction.Edited, oId, Patch: Patch("translation",
                new ReviewTranslation("walk", "en", null, null), translation))));
        Assert.Equal(before, await g.Canonical());
    }

    [OriginalReviewTemporaryFact]
    public async Task PostgreSqlBoundsForeignKeysAndApprovedScopeSuppressionAreEnforced()
    {
        await using var f = await Fixture.CreateAsync();
        var (id, obs, target, after) = await f.Capture("sense");
        var edit = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs,
            Patch: Patch("sense", after, target)));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId));
        await using var db = f.Open();
        await using var tx = await db.Database.BeginTransactionAsync();
        async Task Reject(string sql, string code)
        {
            await tx.CreateSavepointAsync("review_probe");
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Equal(code, error.SqlState);
            await tx.RollbackToSavepointAsync("review_probe");
        }
        await Reject("UPDATE dictionary_correction_review_revisions SET revision_number=17", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_review_revisions SET patch_payload='[]'::jsonb", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_review_revisions SET actor_kind='system'", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_review_events SET result_version=65", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_review_events SET applied_audit=jsonb_build_object()", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_review_revisions SET observation_revision_id='11111111-1111-1111-1111-111111111111'",
            PostgresErrorCodes.ForeignKeyViolation);
        await Reject("UPDATE dictionary_correction_proposals SET selected_review_revision_id=NULL", PostgresErrorCodes.CheckViolation);
        await Reject("UPDATE dictionary_correction_proposals SET review_version=66", PostgresErrorCodes.CheckViolation);
        await Reject("""
            INSERT INTO dictionary_correction_proposals
            (id,word_lexeme_id,reference_language_id,operation_kind,status,capture_contract_version,base_snapshot,created_at_utc,updated_at_utc)
            SELECT '22222222-2222-2222-2222-222222222222',word_lexeme_id,reference_language_id,operation_kind,'pending',
                capture_contract_version,base_snapshot,created_at_utc,updated_at_utc FROM dictionary_correction_proposals
            """, PostgresErrorCodes.UniqueViolation);
        await tx.RollbackAsync();
    }

    [OriginalReviewTemporaryFact]
    public async Task NewMigrationRoundTripsOnlyEmptyTemporaryTablesAndRetainsUsedReviewHistory()
    {
        await using var f = await Fixture.CreateAsync();
        await f.ExecuteMigration("Down");
        Assert.Equal(29, await f.TemporaryTableCount());
        await f.ExecuteMigration("Up");
        Assert.Equal(31, await f.TemporaryTableCount());
        var (id, obs, target, after) = await f.Capture("sense");
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs,
            Patch: Patch("sense", after, target)));
        var error = await Assert.ThrowsAsync<PostgresException>(() => f.ExecuteMigration("Down"));
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal(31, await f.TemporaryTableCount());
        await using var check = f.Open();
        Assert.Single(await check.DictionaryCorrectionReviewRevisions.ToArrayAsync());
        Assert.Single(await check.DictionaryCorrectionReviewEvents.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task PreExistingDuplicateFormsCannotBlockAnUnrelatedReviewedSenseCorrection()
    {
        await using var f = await Fixture.CreateAsync();
        var (id, obs, target, after) = await f.Capture("sense", unrelatedDuplicateForms: true);
        var edit = await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 1, DictionaryCorrectionReviewAction.Edited, obs,
            Patch: Patch("sense", after, target)));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 2, DictionaryCorrectionReviewAction.Approved, DraftId: edit.DraftId));
        await f.Service.ExecuteAsync(new(Guid.NewGuid(), id, 3, DictionaryCorrectionReviewAction.Applied, DraftId: edit.DraftId));
        await using var check = f.Open();
        Assert.Equal(3, await check.WordForms.CountAsync());
        Assert.Equal(2, await check.WordForms.CountAsync(x => x.FormText == "gegangen"));
        Assert.Equal("sich fortbewegen", (await check.WordSenses.SingleAsync(x => x.Id == target)).DefinitionText);
    }

    [OriginalReviewTemporaryFact]
    public async Task SourceCorrectionsInvalidateOnlyDependentDefinitionScopesWithoutReplacingText()
    {
        foreach (var kind in new[] { "sense", "translation" })
        {
            await using var f = await Fixture.CreateAsync();
            var (proposal, observation, target, after) = await f.Capture(kind, withDefinitions: true);
            await using var before = f.Open();
            var original = await before.WordSenseDefinitions.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.DefinitionText, d.SourceId }).ToArrayAsync();
            var draft = await f.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 1, DictionaryCorrectionReviewAction.Edited, observation, Patch: Patch(kind, after, target)));
            await f.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 2, DictionaryCorrectionReviewAction.Approved, DraftId: draft.DraftId));
            await f.Service.ExecuteAsync(new(Guid.NewGuid(), proposal, 3, DictionaryCorrectionReviewAction.Applied, DraftId: draft.DraftId));
            await using var check = f.Open();
            Assert.Equal(original, await check.WordSenseDefinitions.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.DefinitionText, d.SourceId }).ToArrayAsync());
            var ownerId = (await check.DictionaryCorrectionProposals.SingleAsync()).WordLexemeId;
            var english = (await check.Languages.SingleAsync(l => l.Code == "en")).Id;
            var french = (await check.Languages.SingleAsync(l => l.Code == "fr")).Id;
            var states = await check.DictionaryComponentStates.Where(s => s.ComponentType == DictionaryComponentType.SenseDefinitions).ToArrayAsync();
            Assert.Equal(2, states.Single(s => s.WordLexemeId == ownerId && s.ReferenceLanguageId == english).ContentRevision);
            Assert.Equal(kind == "sense" ? 2 : 1, states.Single(s => s.WordLexemeId == ownerId && s.ReferenceLanguageId == french).ContentRevision);
            Assert.Equal(1, states.Single(s => s.WordLexemeId != ownerId).ContentRevision);
            var lookup = new EfDictionaryLookupService(check, new FakeCurrentUserService());
            var result = Assert.Single(await lookup.FindAsync(new("gehen", "de", "de", "en", "de-verb-v1", DateTime.UtcNow)));
            Assert.Null(Assert.Single(result.Lexeme.Senses).ReferenceDefinition);
            Assert.Equal("needs_review", Assert.Single(result.Lexeme.Senses).ReferenceDefinitionStatus);
        }
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private readonly NpgsqlConnection connection;
        private readonly string originalPublicCounts;
        internal readonly TestReviewer Reviewer = new();
        internal readonly Faults Fault = new();
        internal DbContextOptions<LexiLoopDbContext> Options = null!;
        internal EfDictionaryAiRuntimeStore Store = null!;
        internal DictionaryCorrectionReviewService Service = null!;
        internal Guid FormId, LinkedPronunciationId, TranslationId;
        private Fixture(NpgsqlConnection connection, string counts) { this.connection = connection; originalPublicCounts = counts; }

        internal static async Task<Fixture> CreateAsync()
        {
            using var configured = new LexiLoopDbContextFactory().CreateDbContext([]);
            var settings = new NpgsqlConnectionStringBuilder(configured.Database.GetConnectionString());
            Assert.Contains(settings.Host, new[] { "localhost", "127.0.0.1", "::1" });
            Assert.Equal(5432, settings.Port);
            Assert.Equal("lexiloop_dv", settings.Database);
            settings.IncludeErrorDetail = false;
            settings.Pooling = false;
            var connection = new NpgsqlConnection(settings.ConnectionString);
            await connection.OpenAsync();
            var counts = await PublicCounts(connection);
            var f = new Fixture(connection, counts);
            f.Options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(connection).AddInterceptors(f.Fault).Options;
            try
            {
                var script = configured.Database.GenerateCreateScript().Replace("CREATE TABLE ", "CREATE TEMP TABLE ", StringComparison.Ordinal);
                await using (var cmd = new NpgsqlCommand(script, connection) { CommandTimeout = 30 }) await cmd.ExecuteNonQueryAsync();
                await using (var cmd = new NpgsqlCommand("SET search_path = pg_temp, public", connection)) await cmd.ExecuteNonQueryAsync();
                f.Store = new(f.Options, new SystemDateTimeProvider(), correctionReviewer: f.Reviewer);
                f.Service = new(f.Reviewer, f.Store);
                return f;
            }
            catch { await connection.DisposeAsync(); throw; }
        }

        internal LexiLoopDbContext Open() => new(Options);

        internal async Task ExecuteMigration(string direction)
        {
            await using var db = Open();
            var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            typeof(AddDictionaryCorrectionReview).GetMethod(direction, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(new AddDictionaryCorrectionReview(), [builder]);
            var commands = db.GetService<IMigrationsSqlGenerator>().Generate(builder.Operations);
            await using var tx = await connection.BeginTransactionAsync();
            foreach (var command in commands)
            {
                await using var sql = new NpgsqlCommand(command.CommandText, connection, tx) { CommandTimeout = 30 };
                await sql.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
        }

        internal async Task<int> TemporaryTableCount()
        {
            await using var sql = new NpgsqlCommand("SELECT count(*)::integer FROM pg_class WHERE relnamespace=pg_my_temp_schema() AND relkind='r'", connection);
            return (int)(await sql.ExecuteScalarAsync())!;
        }

        internal async Task<(Guid Proposal, Guid Observation, Guid Target, object After)> Capture(string kind,
            bool extraRows = false, bool omitComponents = false, bool unrelatedDuplicateForms = false, bool withDefinitions = false)
        {
            await using var db = Open();
            var de = await db.Languages.SingleAsync(l => l.Code == "de");
            var en = await db.Languages.SingleAsync(l => l.Code == "en");
            var pos = await db.PartsOfSpeech.SingleAsync(p => p.Code == "verb");
            var word = new Word("gehen", de.Id);
            var owner = word.AddLexeme(pos.Id);
            var sense = owner.AddSense(de.Id, "sich bewegen");
            var targetWord = new Word("go", en.Id);
            var targetLexeme = targetWord.AddLexeme();
            db.Words.Add(targetWord);
            var translation = sense.AddTranslation(en.Id, "go", targetWord, targetLexeme);
            TranslationId = translation.Id;
            var form = owner.AddForm("present_3sg", "gehte", "present", "indicative", "third", "singular");
            if (unrelatedDuplicateForms)
            {
                owner.AddForm("past_participle", "gegangen");
                owner.AddForm("past_participle", "gegangen");
            }
            var oldProfile = new DictionaryAiGrammarProfile([], [new("present_3sg", "known", ["gehte"], null)], [], []);
            var grammar = owner.AddGrammarProfile("verb", primaryAuxiliaryVerb: "sein",
                featuresJson: kind == "grammar" ? JsonSerializer.Serialize(new
                {
                    schemaVersion = DictionaryAiGrammarContract.SchemaVersion, customImported = "retained",
                    profile = oldProfile,
                    contributions = new[] { new { sourceId = Guid.NewGuid(), additions = oldProfile } }
                }, DictionaryCorrectionReviewPatch.Json) : null);
            var pronunciation = owner.AddPronunciation("gehen", de.Id, ipa: "[ˈɡeːən]", audioUrl: "private-fixture", audioFormat: "mp3");
            var related = new Word("laufen", de.Id);
            var relatedLexeme = related.AddLexeme(pos.Id);
            var relatedSense = relatedLexeme.AddSense(de.Id, "sich schnell bewegen");
            if (withDefinitions)
            {
                var french = new Language("fr", "French", "Francais", 3); db.Languages.Add(french);
                var definitionSource = new DictionarySource("synthetic-approved-definitions", DictionarySourceKind.Manual); db.DictionarySources.Add(definitionSource);
                sense.AddDefinition(en.Id, "to move from one place to another", definitionSource.Id);
                sense.AddDefinition(french.Id, "se déplacer", definitionSource.Id);
                relatedSense.AddDefinition(en.Id, "to move quickly", definitionSource.Id);
                owner.AddComponentState(DictionaryComponentType.SenseDefinitions, DictionaryComponentCoverageStatus.Complete,
                    DictionaryComponentReviewStatus.AiReviewed, "reference-definition-v1", sense, en.Id, reviewedRevision: 1);
                owner.AddComponentState(DictionaryComponentType.SenseDefinitions, DictionaryComponentCoverageStatus.Complete,
                    DictionaryComponentReviewStatus.AiReviewed, "reference-definition-v1", sense, french.Id, reviewedRevision: 1);
                relatedLexeme.AddComponentState(DictionaryComponentType.SenseDefinitions, DictionaryComponentCoverageStatus.Complete,
                    DictionaryComponentReviewStatus.AiReviewed, "reference-definition-v1", relatedSense, en.Id, reviewedRevision: 1);
            }
            db.Words.Add(related);
            var relation = owner.AddLexicalRelation("synonym", de.Id, "laufen", sense, related, relatedLexeme,
                relatedSense, LexicalRelationResolutionStatus.Resolved);
            FormId = form.Id;
            if (extraRows)
            {
                sense.AddTranslation(en.Id, "walk");
                LinkedPronunciationId = owner.AddPronunciation("gehte", de.Id, form, "[ɡeːtə]", audioUrl: "fixture-audio",
                    audioFormat: "mp3").Id;
            }
            if (!omitComponents)
            {
            owner.AddComponentState(DictionaryComponentType.SenseInventory, DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.NeedsReview, "de-verb-v1");
            owner.AddComponentState(DictionaryComponentType.Translations, DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.NeedsReview, "de-verb-v1", sense, en.Id);
            owner.AddComponentState(DictionaryComponentType.GrammarMorphology, DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.NeedsReview, "de-verb-v1");
            owner.AddComponentState(DictionaryComponentType.Pronunciations, DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.NeedsReview, "de-verb-v1");
            owner.AddComponentState(DictionaryComponentType.LexicalRelations, DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.NeedsReview, "de-verb-v1", sense);
            }
            db.Words.Add(word);
            await db.SaveChangesAsync();
            var operation = kind switch {
                "sense" or "translation" => DictionaryCorrectionOperationKind.CoreCoverage,
                "form" or "grammar" => DictionaryCorrectionOperationKind.GrammarMorphology,
                "pronunciation" => DictionaryCorrectionOperationKind.Pronunciation,
                _ => DictionaryCorrectionOperationKind.LexicalRelations };
            var schema = kind switch {
                "sense" or "translation" => DictionaryCoreCoverageContract.SchemaVersion,
                "form" or "grammar" => DictionaryAiGrammarContract.SchemaVersion,
                "pronunciation" => DictionaryAiPronunciationContract.SchemaVersion,
                _ => DictionaryAiLexicalRelationsContract.SchemaVersion };
            var current = typeof(EfDictionaryAiRuntimeStore).GetMethod("CurrentCorrectionWork", BindingFlags.Instance | BindingFlags.NonPublic,
                [typeof(DictionaryCorrectionOperationKind), typeof(string), typeof(WordLexeme), typeof(Guid), typeof(DictionaryAiLexicalIdentity), typeof(JsonElement?)])!;
            var work = current.Invoke(Store, [operation, schema, owner, en.Id, null, null])!;
            var capture = typeof(EfDictionaryAiRuntimeStore).GetMethod("CorrectionBaseAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var snapshot = await (Task<string>)capture.Invoke(Store, [db, work, en.Id, CancellationToken.None])!;
            var proposal = new DictionaryCorrectionProposal(owner.Id, en.Id, operation, snapshot, DateTime.UtcNow);
            var observation = proposal.AddObservation(Guid.NewGuid(), Guid.NewGuid(),
                "{\"suggestions\":[],\"evidence\":[]}", "fixture", "fixture", null, "fixture-v1", schema, "de-verb-v1", "fixture-v1", DateTime.UtcNow);
            db.DictionaryCorrectionProposals.Add(proposal);
            // Simulate retained observations after their transient work row has expired (the approved nullable FK).
            db.Entry(observation).Property(x => x.OriginWorkItemId).CurrentValue = null;
            await db.SaveChangesAsync();
            return kind switch {
                "sense" => (proposal.Id, observation.Id, sense.Id, new ReviewSense("sich fortbewegen", "de", null, null, null)),
                "translation" => (proposal.Id, observation.Id, translation.Id, new ReviewTranslation("walk", "en", null, null)),
                "form" => (proposal.Id, observation.Id, form.Id, new ReviewForm("geht", "present", "indicative", "third", "singular", null, null, null, null)),
                "grammar" => (proposal.Id, observation.Id, grammar.Id, new ReviewGrammar("sein", true, false, false, "intransitive", "irregular", "Reviewed",
                    oldProfile with { PrincipalParts = [new("present_3sg", "known", ["geht"], null)] })),
                "pronunciation" => (proposal.Id, observation.Id, pronunciation.Id, new ReviewPronunciation("gehen", "[ˈɡeːn]", null, null)),
                _ => (proposal.Id, observation.Id, relation.Id, new ReviewRelation("schreiten"))
            };
        }

        internal async Task<string> Canonical()
        {
            await using var db = Open();
            return JsonSerializer.Serialize(new {
                senses = await db.WordSenses.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.DefinitionText, s.UsageNote, s.SourceId }).ToArrayAsync(),
                translations = await db.SenseTranslations.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.TranslationText, s.SourceId }).ToArrayAsync(),
                forms = await db.WordForms.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.FormText, s.SourceId }).ToArrayAsync(),
                grammar = await db.WordGrammarProfiles.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.FeaturesJson, s.IsIrregular, s.SourceId }).ToArrayAsync(),
                pronunciation = await db.Pronunciations.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.Ipa, s.AudioUrl, s.SourceId }).ToArrayAsync(),
                relations = await db.LexicalRelations.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.TargetText, s.SourceId }).ToArrayAsync(),
                states = await db.DictionaryComponentStates.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.ContentRevision, s.ReviewStatus }).ToArrayAsync()
            });
        }

        private static async Task<string> PublicCounts(NpgsqlConnection connection)
        {
            await using var cmd = new NpgsqlCommand("""
                SELECT (SELECT count(*) FROM information_schema.tables WHERE table_schema='public')::text || ':' ||
                    (SELECT count(*) FROM public.word_senses)::text || ':' ||
                    (SELECT count(*) FROM public.sense_translations)::text || ':' ||
                    (SELECT count(*) FROM public.dictionary_correction_proposals)::text || ':' ||
                    (SELECT count(*) FROM public.dictionary_sources)::text || ':' ||
                    (SELECT count(*) FROM public."__EFMigrationsHistory")::text
                """, connection);
            return (string)(await cmd.ExecuteScalarAsync())!;
        }

        public async ValueTask DisposeAsync()
        {
            try { Assert.Equal(originalPublicCounts, await PublicCounts(connection)); }
            finally { await connection.DisposeAsync(); }
        }
    }

    internal sealed class Faults : DbTransactionInterceptor, IDbCommandInterceptor
    {
        internal bool FailWrite;
        internal bool UncertainCommit;
        public ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData data,
            DbDataReader result, CancellationToken token = default)
        {
            if (FailWrite && command.CommandText.Replace("\"", "").Contains("UPDATE word_senses", StringComparison.Ordinal))
            { FailWrite = false; result.Dispose(); throw new InvalidOperationException("Injected review write failure after database execution."); }
            return ValueTask.FromResult(result);
        }
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData data, CancellationToken token = default)
        {
            if (UncertainCommit) { UncertainCommit = false; throw new NpgsqlException("Injected lost commit acknowledgement."); }
            return Task.CompletedTask;
        }
    }
}
