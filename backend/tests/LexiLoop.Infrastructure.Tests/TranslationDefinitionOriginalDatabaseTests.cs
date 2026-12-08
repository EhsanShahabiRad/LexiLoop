using System.Reflection;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

public sealed class TranslationDefinitionOriginalDatabaseFactAttribute : FactAttribute
{
    public TranslationDefinitionOriginalDatabaseFactAttribute()
    {
        if(Environment.GetEnvironmentVariable("LEXILOOP_VERIFY_TRANSLATION_DEFINITIONS")!="1")
            Skip="Explicit original-local-database rollback verification is not enabled.";
    }
}

[Collection("Dictionary query dispatch")]
public sealed class TranslationDefinitionOriginalDatabaseTests
{
    [TranslationDefinitionOriginalDatabaseFact]
    public async Task VerifiedDefinitionsPersistAndProjectIndependentlyAndRollbackLeavesNoTestRows()
    {
        await using var db=new LexiLoopDbContextFactory().CreateDbContext([]);
        var connection=new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        Assert.Contains(connection.Host,new[]{"localhost","127.0.0.1"});Assert.Equal(5432,connection.Port);Assert.Equal("lexiloop_dv",connection.Database);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(2,await db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM information_schema.columns WHERE table_schema='public' AND table_name='sense_translations' AND column_name IN ('reference_definition_text','reference_definition_source_id') AND is_nullable='YES'").SingleAsync());
        Assert.Equal(1,await db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM pg_constraint WHERE conname='FK_sense_translations_reference_definition_source' AND confdeltype='r'").SingleAsync());
        Assert.Equal(1,await db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM pg_constraint WHERE conname='CK_sense_translations_reference_definition'").SingleAsync());
        Assert.Equal(1,await db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM pg_indexes WHERE schemaname='public' AND indexname='IX_sense_translations_reference_definition_source_id'").SingleAsync());
        Guid wordId,sourceId;
        await using(var tx=await db.Database.BeginTransactionAsync())
        {
            var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");
            var pos=await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb");
            var word=new Word("translation-verification-"+Guid.NewGuid().ToString("N"),de.Id);wordId=word.Id;
            var owner=word.AddLexeme(pos.Id);var sense=owner.AddSense(de.Id,"sich zu Fuß fortbewegen");
            var walk=sense.AddTranslation(en.Id,"walk");var go=sense.AddTranslation(en.Id,"go");
            var source=new DictionarySource("Synthetic rollback-only definition verification",DictionarySourceKind.Dataset);sourceId=source.Id;
            db.Words.Add(word);db.DictionarySources.Add(source);await db.SaveChangesAsync();
            var input=TranslationDefinitionTests.Focus();var candidate=TranslationDefinitionTests.Details(input);
            var work=DictionaryCorrectionContractTests.Work(input);var quality=DictionaryAiCoreQualityContract.Create(work,candidate);
            work.ApproveCoreQuality(candidate,new(quality.SchemaVersion,quality.Stage,"completed",
                new(quality.Candidates.Select(i=>new DictionaryAiCoreQualityAssessment(i.Reference,"pass",[],null)).ToArray()),[],null));
            var options=new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options;
            var store=new EfDictionaryAiRuntimeStore(options,new SystemDateTimeProvider());
            var method=typeof(EfDictionaryAiRuntimeStore).GetMethod("CommitTranslationDefinitionsAsync",BindingFlags.NonPublic|BindingFlags.Instance)!;
            async Task<bool> Commit(object result) => await (Task<bool>)method.Invoke(store,[db,owner,sense,en.Id,work,result,"sense_1",source.Id,CancellationToken.None])!;
            Assert.True(await Commit(candidate));Assert.False(await Commit(candidate));
            var result=Assert.Single(await new EfDictionaryLookupService(db,new FakeCurrentUserService()).FindAsync(new(word.Text,"de","de","en","de-verb-v1",DateTime.UtcNow)));
            var translations=result.Lexeme.Senses.Single().Translations;
            Assert.Equal("To travel on foot by taking steps.",translations.Single(t=>t.Id==walk.Id).ReferenceDefinition!.Text);
            Assert.Equal("To move to a place, on foot in this use.",translations.Single(t=>t.Id==go.Id).ReferenceDefinition!.Text);
            Assert.Equal(2,await db.SenseTranslations.CountAsync(t=>t.SenseId==sense.Id && t.ReferenceDefinitionSourceId==source.Id));
            Assert.Empty(await db.UserMeanings.Where(m=>m.SenseTranslationId==walk.Id||m.SenseTranslationId==go.Id).ToArrayAsync());
            var definitionState=owner.ComponentStates.Single(s=>s.ComponentType==DictionaryComponentType.SenseDefinitions);
            definitionState.InvalidateAfterReviewedChange(false,DateTime.UtcNow);await db.SaveChangesAsync();
            Assert.False(await Commit(candidate));Assert.Null(definitionState.ReviewedRevision);
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();Assert.False(await db.Words.AnyAsync(w=>w.Id==wordId));Assert.False(await db.DictionarySources.AnyAsync(s=>s.Id==sourceId));
    }
}
