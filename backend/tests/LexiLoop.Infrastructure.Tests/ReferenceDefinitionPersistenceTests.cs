using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Persistence.Migrations;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System.Reflection;

namespace LexiLoop.Infrastructure.Tests;

public sealed class ReferenceDefinitionPersistenceTests
{
    [Fact]
    public void DefinitionModelAndMigrationContainOnlyTheApprovedAdditiveScope()
    {
        using var db=new LexiLoopDbContextFactory().CreateDbContext(["--offline-model"]);
        var model=db.GetService<IDesignTimeModel>().Model;
        var definition=model.FindEntityType(typeof(WordSenseDefinition))!;
        Assert.Equal("word_sense_definitions",definition.GetTableName());
        Assert.Equal(9,definition.GetProperties().Count());Assert.Equal(3,definition.GetForeignKeys().Count());
        Assert.All(definition.GetForeignKeys(),f=>Assert.Equal(DeleteBehavior.Restrict,f.DeleteBehavior));
        Assert.Equal(3,definition.GetIndexes().Count());Assert.Equal(2,definition.GetCheckConstraints().Count());
        Assert.Equal(new[]{nameof(WordSenseDefinition.WordSenseId),nameof(WordSenseDefinition.LanguageId)},
            Assert.Single(definition.GetIndexes(),i=>i.IsUnique).Properties.Select(p=>p.Name));
        var builder=new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        typeof(AddReferenceLanguageSenseDefinitions).GetMethod("Up",BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(new AddReferenceLanguageSenseDefinitions(),[builder]);
        var create=Assert.Single(builder.Operations.OfType<CreateTableOperation>());
        Assert.Equal("word_sense_definitions",create.Name);Assert.Equal(9,create.Columns.Count);Assert.Equal(3,create.ForeignKeys.Count);
        Assert.All(builder.Operations,o=>Assert.True(o is CreateTableOperation or CreateIndexOperation or DropCheckConstraintOperation or AddCheckConstraintOperation));
        Assert.Contains(builder.Operations.OfType<AddCheckConstraintOperation>(),o=>o.Name=="CK_dqj_shape"&&o.Sql.Contains("sense-details-v2"));
        Assert.Contains(builder.Operations.OfType<AddCheckConstraintOperation>(),o=>o.Name=="CK_dictionary_component_states_valid_scope"&&o.Sql.Contains("sense_definitions"));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task EqualEnglishEquivalentsKeepSeparateDefinitionsAndReferenceLanguagesDoNotOverwriteSource()
    {
        await using var db=new LexiLoopDbContext(new DbContextOptionsBuilder<LexiLoopDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var de=new Language("de","German","Deutsch",1);var en=new Language("en","English","English",2);var fr=new Language("fr","French","Francais",3);
        var pos=new PartOfSpeech("Verb","verb",1);db.AddRange(de,en,fr,pos);
        var word=new Word("sein",de.Id);var owner=word.AddLexeme(pos.Id);
        var source=new[]{"existieren; vorhanden sein","sich an einem Ort oder in einem Zustand befinden","als Eigenschaft oder Identität gelten"};
        var english=new[]{"to exist or be present","to be in a particular place or condition","to have a particular quality or identity"};
        for(var i=0;i<source.Length;i++)
        {
            var sense=owner.AddSense(de.Id,source[i],displayOrder:i);sense.AddTranslation(en.Id,"be");
            sense.AddDefinition(en.Id,english[i]);
            if(i==0){sense.AddTranslation(en.Id,"exist");sense.AddDefinition(fr.Id,"exister ou être présent");sense.AddTranslation(fr.Id,"exister");}
        }
        db.Words.Add(word);await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var lookup=new EfDictionaryLookupService(db,new FakeCurrentUserService());
        var result=Assert.Single(await lookup.FindAsync(new("sein","de","de","en","de-verb-v1",DateTime.UtcNow)));
        Assert.Equal(english,result.Lexeme.Senses.Select(s=>s.ReferenceDefinition!.Text));
        Assert.All(result.Lexeme.Senses,s=>{Assert.Equal("ready",s.ReferenceDefinitionStatus);Assert.Equal("en",s.ReferenceDefinition!.LanguageCode);});
        Assert.Equal(source,result.Lexeme.Senses.Select(s=>s.DefinitionText));Assert.Equal(2,result.Lexeme.Senses[0].Translations.Count);
        var french=Assert.Single(await lookup.FindAsync(new("sein","de","de","fr","de-verb-v1",DateTime.UtcNow)));
        var first=Assert.Single(french.Lexeme.Senses);Assert.Equal("exister ou être présent",first.ReferenceDefinition!.Text);Assert.Equal("fr",first.ReferenceDefinition.LanguageCode);
        Assert.Equal(4,await db.WordSenseDefinitions.CountAsync());Assert.Empty(await db.UserMeanings.ToArrayAsync());Assert.Empty(db.ChangeTracker.Entries());
        var tracked=await db.WordLexemes.Include(o=>o.Senses).SingleAsync();var selected=tracked.Senses.Single(s=>s.Id==result.Lexeme.Senses[0].Id);
        var state=tracked.AddComponentState(DictionaryComponentType.SenseDefinitions,DictionaryComponentCoverageStatus.Complete,
            DictionaryComponentReviewStatus.AiReviewed,"reference-definition-v1",selected,en.Id,reviewedRevision:1);
        db.DictionaryComponentStates.Add(state);await db.SaveChangesAsync();state.InvalidateAfterReviewedChange(false,DateTime.UtcNow);await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var held=Assert.Single(await lookup.FindAsync(new("sein","de","de","en","de-verb-v1",DateTime.UtcNow)));
        Assert.Null(held.Lexeme.Senses[0].ReferenceDefinition);Assert.Equal("needs_review",held.Lexeme.Senses[0].ReferenceDefinitionStatus);
        Assert.Equal("ready",held.Lexeme.Senses[1].ReferenceDefinitionStatus);Assert.Equal(4,await db.WordSenseDefinitions.CountAsync());
    }

    [Fact]
    public void DomainRejectsDuplicateLanguageAndInvalidTextWithoutChangingInternalSense()
    {
        var word=new Word("sein",Guid.NewGuid());var owner=word.AddLexeme(Guid.NewGuid());var sense=owner.AddSense(word.LanguageId,"existieren");
        var language=Guid.NewGuid();var definition=sense.AddDefinition(language," e\u0301 ");
        Assert.Equal("é",definition.DefinitionText);Assert.Equal("é",definition.NormalizedDefinitionText);
        Assert.Throws<InvalidOperationException>(()=>sense.AddDefinition(language,"another definition"));
        Assert.Throws<ArgumentException>(()=>sense.AddDefinition(Guid.NewGuid(),new string('x',513)));
        Assert.Throws<ArgumentException>(()=>sense.AddDefinition(Guid.NewGuid(),"invalid\ntext"));
        Assert.Equal("existieren",sense.DefinitionText);Assert.Single(sense.Definitions);
    }
}
