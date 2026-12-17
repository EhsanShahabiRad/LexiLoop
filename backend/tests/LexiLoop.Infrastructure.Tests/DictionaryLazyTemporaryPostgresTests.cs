using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Persistence.Migrations;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LexiLoop.Infrastructure.Tests;

[Collection("Dictionary query dispatch")]
public sealed class DictionaryLazyTemporaryPostgresTests
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);

    [OriginalReviewTemporaryFact]
    public async Task ColdCoreThenSelectedSenseAndContinuationUseOnlyExplicitJobs()
    {
        await using var f=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        var clock=new Clock();await using var gate=new DictionaryQueryDispatchGate(clock);
        var limiter=new OpenAiDictionaryCallLimiter(clock);var budget=new OpenAiDictionaryRunBudget(1m);
        var allocation=new OpenAiDictionaryQueryAllocation(budget,true);
        await using(var db=new LexiLoop.Infrastructure.Persistence.LexiLoopDbContextFactory().CreateDbContext([])){
            db.Database.SetConnectionString(new Npgsql.NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()){Pooling=false}.ConnectionString);
            var mockConnection=new Npgsql.NpgsqlConnection(db.Database.GetConnectionString());
            await mockConnection.OpenAsync();
            // Fake HTTP and TEMP tables: do not acquire the running API's global session lock.
            typeof(DictionaryQueryDispatchGate).GetField("connection",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(gate,mockConnection);
            typeof(DictionaryQueryDispatchGate).GetField("readyAt",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(gate,clock.GetUtcNow());
        }
        clock.Now=clock.Now.AddSeconds(61);Assert.True(gate.Ready);
        var store=new EfDictionaryAiRuntimeStore(f.Options,clock,queryPolicy:new(true),queryAllocation:allocation,
            queryGate:gate,queryLimiter:limiter,queryUser:new FakeCurrentUserService());
        var calls=new List<string>();var uncertain=false;var unknownBilling=false;
        using var transport=new OpenAiDictionaryTransport(new HttpClient(new Handler(body=>{
            var input=JsonNode.Parse(body)!;var request=JsonNode.Parse(input["input"]!.GetValue<string>())!;
            var schema=request["schemaVersion"]!.GetValue<string>();calls.Add(schema);
            if(input["max_output_tokens"] is null)return OpenAiDictionaryTestRig.Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            if(unknownBilling)return OpenAiDictionaryTestRig.Reply("{\"status\":\"completed\",\"output\":[]}");
            object response;
            if(schema is DictionaryAiCoreQualityContract.SchemaVersion or DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema){
                var check=request.Deserialize<DictionaryAiCoreQualityRequest>(Json)!;
                response=new DictionaryAiCoreQualityResult(check.SchemaVersion,check.Stage,"completed",new(check.Candidates.Select(c=>
                    new DictionaryAiCoreQualityAssessment(c.Reference,"pass",[],null)).ToArray()),[],null);
            }else if(schema==DictionaryLazyContract.ResolutionSchema){
                response=DictionaryVerbResolutionContractTests.Result(request["queryText"]!.GetValue<string>());
            }else if(schema==DictionaryLazyContract.CoreV3Schema){
                var core=DictionaryLazyContractTests.CoreResult();
                var candidate=core.Data!.Candidates[0] with{ExistingLexemeRef=request["existingData"]![0]!["reference"]!.GetValue<string>()};
                core=core with{Data=core.Data with{Candidates=[candidate with{Senses=[candidate.Senses[0],candidate.Senses[0] with{
                    Reference="new_sense_2",DefinitionText="funktionieren oder moeglich sein"}]}]}};
                var reference=DictionaryReferenceDefinitionTests.Core(core);
                var data=reference.Data! with{Candidates=reference.Data!.Candidates.Select(o=>o with{Senses=o.Senses.Select(s=>s with{
                    ReferenceDefinition=new("uncertain","en",null,"missing_context")}).ToArray()}).ToArray()};
                response=request["pageNumber"]!.GetValue<int>()==2
                    ?new DictionaryVerbCoreV3Result(schema,"query_resolution","completed",data,[],null,
                        data.Candidates.SelectMany(o=>o.Senses.SelectMany(s=>s.Translations.Select(t=>new DictionaryTranslationDefinitionAssessment(
                            s.Reference,t.TranslationText,null,new("assessed","en","To express this selected use as "+t.TranslationText+".",null))))).ToArray())
                    :new DictionaryVerbCoreV3Result(schema,"query_resolution","completed",new("word",[],"exhausted"),[],null,[]);
            }else if(schema==DictionaryLazyContract.DetailsV3Schema){
                var focused=request.Deserialize<DictionarySenseDetailsV3Request>(Json)!;var sense=focused.ExistingData.Senses.Single();
                response=uncertain?new DictionarySenseDetailsV3Result(schema,"lexical_relations","uncertain",null,[],"insufficient_confidence",[])
                    :new DictionarySenseDetailsV3Result(schema,"lexical_relations","completed",
                        new("assessed","Bewegung zu einem Ziel.",
                            sense.Translations.Select(t=>new DictionarySenseTranslationNote(t.Reference,"assessed","Movement.")).ToArray(),
                            [new(sense.Reference,"synonym","assessed",[],[new("laufen","de",null,null)]),new(sense.Reference,"antonym","assessed",[],[])],
                            new("uncertain","en",null,"missing_context")),[],null,
                        focused.RequestedTranslationDefinitions.Select(t=>new DictionaryTranslationDefinitionAssessment(t.SenseRef,t.TranslationText,t.TranslationRef,
                            new("assessed","en","To move towards a destination using "+t.TranslationText+".",null))).ToArray());
            }else if(schema==DictionaryLazyContract.GrammarSchema){
                var section=request.Deserialize<DictionaryVerbGrammarSectionRequest>(Json)!;var selector=section.Selector;
                var form=selector.Person=="first"?"gehe":"gehst";
                response=new DictionaryVerbGrammarSectionResult(schema,"grammar_morphology","completed",
                    new([],[],[new(form,"finite",selector.Mood,selector.Tense,selector.Person,selector.Number)],
                        new([],[],[new(selector.Mood!,selector.Tense!,selector.Person!,selector.Number,"known",[form],null)],[])),[],null);
            }else throw new InvalidOperationException("Unexpected eager provider request: "+schema);
            return OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(JsonSerializer.Serialize(response,response.GetType(),Json), model: input["model"]!.GetValue<string>()).ToJsonString());
        })),()=>"synthetic-local-test-credential");
        var provider=new OpenAiDictionaryProvider(transport,limiter,[store],true,clock,budget);
        await using var canonical=f.Open();var lookup=new EfDictionaryLookupService(canonical,new FakeCurrentUserService());
        var coordinator=new DictionaryAiCoordinator(store,lookup,provider,provider,provider,provider,provider,provider,clock,new(false));
        var query=new DictionaryResolutionRequest("gehen","de","de","en");
        var start=await store.StartAsync(query,clock.UtcNow,default);Assert.Equal("admitted",start.Admission);
        Assert.Empty(calls);Assert.True(await coordinator.ProcessNextAsync(default));
        Assert.True(await coordinator.ProcessNextAsync(default));
        var read=await store.ReadAsync(start.OperationId!.Value,null,default);
        var match=Assert.Single(read.Matches);Assert.Equal(8,calls.Count);
        await using(var check=f.Open()){
            Assert.Null((await check.DictionaryQueryOperations.SingleAsync()).LastFailureCode);
            Assert.Empty(await check.WordGrammarProfiles.ToArrayAsync());Assert.Empty(await check.LexicalRelations.ToArrayAsync());
            Assert.Empty(await check.UserMeanings.ToArrayAsync());Assert.Equal(8,await check.DictionaryQueryAttempts.CountAsync());
        }
        var hit=await store.StartAsync(query,clock.UtcNow,default);Assert.Equal("cached",hit.Admission);
        Assert.False(await coordinator.ProcessNextAsync(default));Assert.Equal(8,calls.Count);
        Assert.Equal(2,match.Lexeme.Senses.Count);var senseId=match.Lexeme.Senses[0].Id;
        var detail=await store.RequestDetailsAsync(new(match.Lexeme.Id,senseId,"en","sense_details"),default);
        Assert.Equal("pending",detail.Status);Assert.True(await coordinator.ProcessNextAsync(default));
        var ready=await store.ReadDetailsAsync(detail.RequestId!.Value,default);Assert.Equal("ready",ready.Status);
        Assert.Equal(senseId,Assert.Single(ready.Match!.Lexeme.Senses).Id);Assert.Equal(10,calls.Count);
        Assert.Equal("laufen",Assert.Single(ready.Match.Lexeme.LexicalRelations).TargetText);
        var cached=await store.RequestDetailsAsync(new(match.Lexeme.Id,senseId,"en","sense_details"),default);
        Assert.Equal("ready",cached.Status);Assert.Equal(10,calls.Count);
        var wrong=await store.RequestDetailsAsync(new(match.Lexeme.Id,Guid.NewGuid(),"en","sense_details"),default);
        Assert.Equal("not_found",wrong.Status);
        var current=await store.ReadAsync(start.OperationId.Value,null,default);
        var cursor=new DictionaryCoreContinuationRequest(start.OperationId.Value,current.Progress!.ResultRevision,3);
        Assert.Equal("admitted",(await store.ContinueCoreAsync(cursor,default)).Admission);
        Assert.True(await coordinator.ProcessNextAsync(default));Assert.Equal(12,calls.Count);
        Assert.Equal("admitted",(await store.ContinueCoreAsync(cursor,default)).Admission);
        Assert.False(await coordinator.ProcessNextAsync(default));Assert.Equal(12,calls.Count);
        var slot=new DictionaryDetailsRequest(match.Lexeme.Id,null,"en","grammar_morphology",new("active_slot","indicative","present","first","singular"));
        var slotTwo=slot with{Selector=slot.Selector! with{Person="second"}};
        var firstSlot=await store.RequestDetailsAsync(slot,default);
        var duplicateSlot=await store.RequestDetailsAsync(slot,default);Assert.Equal(firstSlot.RequestId,duplicateSlot.RequestId);
        var secondSlot=await store.RequestDetailsAsync(slotTwo,default);Assert.NotEqual(firstSlot.RequestId,secondSlot.RequestId);
        Assert.True(await coordinator.ProcessNextAsync(default));Assert.True(await coordinator.ProcessNextAsync(default));
        Assert.Equal("ready",(await store.ReadDetailsAsync(firstSlot.RequestId!.Value,default)).Status);
        Assert.Equal("ready",(await store.ReadDetailsAsync(secondSlot.RequestId!.Value,default)).Status);
        Assert.Equal(16,calls.Count);
        uncertain=true;
        var review=await store.RequestDetailsAsync(new(match.Lexeme.Id,match.Lexeme.Senses[1].Id,"en","sense_details"),default);
        Assert.Equal("pending",review.Status);Assert.True(await coordinator.ProcessNextAsync(default));
        Assert.Equal("needs_review",(await store.ReadDetailsAsync(review.RequestId!.Value,default)).Status);
        Assert.Equal(18,calls.Count);
        clock.Now=clock.Now.AddSeconds(61);unknownBilling=true;
        var unknown=await store.StartAsync(new("machen","de","de","en"),clock.UtcNow,default);
        Assert.Equal("admitted",unknown.Admission);Assert.True(await coordinator.ProcessNextAsync(default));
        Assert.False(allocation.IsActive);Assert.Equal(20,calls.Count);
        await using(var check=f.Open()){
            Assert.Single(await check.DictionaryQueryAttempts.Where(a=>a.State==DictionaryQueryAttemptState.Unknown).ToArrayAsync());
            Assert.Equal("unknown_billing",(await check.DictionaryQueryOperations.SingleAsync(r=>r.Id==unknown.OperationId)).LastFailureCode);
            Assert.Single(await check.DictionaryCorrectionProposals.ToArrayAsync());
            Assert.Single(await check.DictionaryCorrectionProposalRevisions.ToArrayAsync());
            Assert.Equal(2,await check.WordSenses.CountAsync());Assert.Equal(2,await check.SenseTranslations.CountAsync());
            Assert.Empty(await check.UserMeanings.ToArrayAsync());Assert.Empty(await check.CollectionItems.ToArrayAsync());
        }
    }

    [OriginalReviewTemporaryFact]
    public async Task MigrationPreservesLegacyRootAndProtectsNewHistoryOnDowngrade()
    {
        await using var f=await DictionaryCorrectionReviewTemporaryPostgresTests.Fixture.CreateAsync();
        await using var db=f.Open();
        async Task Migrate(string direction){
            var builder=new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            typeof(AddLazyVerbFlow).GetMethod(direction,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(new AddLazyVerbFlow(),[builder]);
            foreach(var command in db.GetService<IMigrationsSqlGenerator>().Generate(builder.Operations))
                await db.Database.ExecuteSqlRawAsync(command.CommandText);
        }
        await Migrate("Down");
        var de=await db.Languages.Where(l=>l.Code=="de").Select(l=>l.Id).SingleAsync();
        var en=await db.Languages.Where(l=>l.Code=="en").Select(l=>l.Id).SingleAsync();
        var now=DateTime.UtcNow;var legacy=new DictionaryQueryOperation("legacy",de,de,en,Guid.NewGuid(),"{}",now,now);
        legacy.Close(now);db.Add(legacy);db.Entry(legacy).Property(p=>p.LimitsVersion).CurrentValue="lexiloop-ai-query-operation-limits-v3-r4";
        await db.SaveChangesAsync();await Migrate("Up");db.ChangeTracker.Clear();
        Assert.Equal("lexiloop-ai-query-operation-limits-v3-r4",(await db.DictionaryQueryOperations.SingleAsync()).LimitsVersion);
        db.Add(new DictionaryQueryOperation("new",de,de,en,Guid.NewGuid(),"{}",now,now));await db.SaveChangesAsync();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(()=>Migrate("Down"));
        Assert.Equal(2,await db.DictionaryQueryOperations.CountAsync());
    }
    private sealed class Clock:TimeProvider,IDateTimeProvider{internal DateTimeOffset Now=DateTimeOffset.UtcNow;public DateTime UtcNow=>Now.UtcDateTime;public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Handler(Func<string,HttpResponseMessage> respond):HttpMessageHandler{
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>respond(await request.Content!.ReadAsStringAsync(token));
    }
}
