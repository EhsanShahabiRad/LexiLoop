using System.Reflection;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace LexiLoop.Infrastructure.Tests;

[Collection("Dictionary query dispatch")]
public sealed class ReferenceDefinitionTemporaryPostgresTests
{
    [OriginalReviewTemporaryFact]
    public async Task EmptyTemporaryMigrationRoundTripsAndRetainedDefinitionsPreventDestructiveDown()
    {
        await using var f=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        Assert.Equal(31,await f.TemporaryTableCount());await Migrate(f,"Down");Assert.Equal(30,await f.TemporaryTableCount());
        await Migrate(f,"Up");Assert.Equal(31,await f.TemporaryTableCount());
        await using(var db=f.Open())
        {
            var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");
            var word=new Word("sein",de.Id);var sense=word.AddLexeme((await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb")).Id).AddSense(de.Id,"existieren");
            sense.AddDefinition(en.Id,"to exist or be present");db.Words.Add(word);await db.SaveChangesAsync();
        }
        var error=await Assert.ThrowsAsync<PostgresException>(()=>Migrate(f,"Down"));Assert.Equal("P0001",error.SqlState);
        Assert.Equal(31,await f.TemporaryTableCount());await using var check=f.Open();Assert.Single(await check.WordSenseDefinitions.ToArrayAsync());
    }

    [OriginalReviewTemporaryFact]
    public async Task UniqueScopeProtectsInterleavedWritersAndOtherReferenceLanguagesRemainIndependent()
    {
        await using var f=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();Guid senseId,englishId;
        await using(var db=f.Open())
        {
            var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");englishId=en.Id;
            var word=new Word("sein",de.Id);var sense=word.AddLexeme((await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb")).Id).AddSense(de.Id,"existieren");
            senseId=sense.Id;db.Words.Add(word);await db.SaveChangesAsync();
        }
        await using var first=f.Open();await using var second=f.Open();
        var a=await first.WordSenses.SingleAsync(s=>s.Id==senseId);var b=await second.WordSenses.SingleAsync(s=>s.Id==senseId);
        first.WordSenseDefinitions.Add(a.AddDefinition(englishId,"to exist or be present"));
        second.WordSenseDefinitions.Add(b.AddDefinition(englishId,"a competing explanation"));
        await first.SaveChangesAsync();var collision=await Assert.ThrowsAsync<DbUpdateException>(()=>second.SaveChangesAsync());
        Assert.Equal("23505",Assert.IsType<PostgresException>(collision.InnerException).SqlState);
        await using(var db=f.Open())
        {
            var french=new Language("fr","French","Francais",3);db.Languages.Add(french);
            var sense=await db.WordSenses.Include(s=>s.Definitions).SingleAsync(s=>s.Id==senseId);
            db.WordSenseDefinitions.Add(sense.AddDefinition(french.Id,"exister ou être présent"));await db.SaveChangesAsync();
            Assert.Equal(2,await db.WordSenseDefinitions.CountAsync());Assert.Equal("existieren",sense.DefinitionText);
        }
        await using(var db=f.Open())
        {
            var error=await Assert.ThrowsAsync<PostgresException>(()=>db.WordSenses.Where(s=>s.Id==senseId).ExecuteDeleteAsync());
            Assert.Equal("23503",error.SqlState);Assert.Equal(2,await db.WordSenseDefinitions.CountAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task DatabaseChecksRejectEmptyDefinitionAndInvalidSenseReferenceScope()
    {
        await using var f=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();Guid definitionId,stateId;
        await using(var db=f.Open())
        {
            var de=await db.Languages.SingleAsync(l=>l.Code=="de");var en=await db.Languages.SingleAsync(l=>l.Code=="en");
            var word=new Word("sein",de.Id);var owner=word.AddLexeme((await db.PartsOfSpeech.SingleAsync(p=>p.Code=="verb")).Id);
            var sense=owner.AddSense(de.Id,"existieren");var definition=sense.AddDefinition(en.Id,"to exist or be present");definitionId=definition.Id;
            var state=owner.AddComponentState(DictionaryComponentType.SenseDefinitions,DictionaryComponentCoverageStatus.Complete,
                DictionaryComponentReviewStatus.AiReviewed,"reference-definition-v1",sense,en.Id,reviewedRevision:1);stateId=state.Id;
            db.Words.Add(word);await db.SaveChangesAsync();
        }
        await using(var db=f.Open())
        {
            var invalid=await Assert.ThrowsAsync<PostgresException>(()=>db.WordSenseDefinitions.Where(d=>d.Id==definitionId).ExecuteUpdateAsync(set=>set.SetProperty(d=>d.DefinitionText," ")));
            Assert.Equal("23514",invalid.SqlState);
            var scope=await Assert.ThrowsAsync<PostgresException>(()=>db.DictionaryComponentStates.Where(s=>s.Id==stateId).ExecuteUpdateAsync(set=>set.SetProperty(s=>s.ReferenceLanguageId,(Guid?)null)));
            Assert.Equal("23514",scope.SqlState);Assert.Equal("to exist or be present",(await db.WordSenseDefinitions.FindAsync(definitionId))!.DefinitionText);
        }
    }

    private static async Task Migrate(DictionaryCorrectionReviewTemporaryPostgresTests.Fixture f,string direction)
    {
        await using var db=f.Open();var builder=new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        typeof(AddReferenceLanguageSenseDefinitions).GetMethod(direction,BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(new AddReferenceLanguageSenseDefinitions(),[builder]);
        var commands=db.GetService<IMigrationsSqlGenerator>().Generate(builder.Operations);
        await using var transaction=await db.Database.BeginTransactionAsync();
        foreach(var command in commands)await db.Database.ExecuteSqlRawAsync(command.CommandText);
        await transaction.CommitAsync();
    }
}
