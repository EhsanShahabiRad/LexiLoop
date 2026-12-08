using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Tests;

public sealed class OpenAiResponseAndVerbResolutionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitFinalAnswerIsSelectedWithoutTreatingCommentaryAsDictionaryJson(bool finalFirst)
    {
        using var rig=new OpenAiDictionaryTestRig();
        rig.Respond=(call,_)=>{
            if(call.IsCount)return Task.FromResult(rig.DefaultReply(call));
            var envelope=OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(rig.Fixture.QueryResult));
            var output=envelope["output"]!.AsArray();output[0]!["phase"]="final_answer";
            var commentary=output[0]!.DeepClone();commentary["phase"]="commentary";
            commentary["content"]![0]!["text"]="private-commentary-not-dictionary-json";
            output.Insert(finalFirst?1:0,commentary);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(envelope.ToJsonString()));
        };
        var result=await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        Assert.Equal("completed",result.Status);Assert.Equal(2,rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData("commentary_only","incomplete_provider_response")]
    [InlineData("unphased_with_commentary","incomplete_provider_response")]
    [InlineData("two_finals","incomplete_provider_response")]
    [InlineData("unknown_phase","unexpected_provider_output")]
    [InlineData("numeric_phase","unexpected_provider_output")]
    [InlineData("unfinished_commentary","unexpected_provider_output")]
    [InlineData("refusal_commentary","provider_refusal")]
    public async Task PhaseSelectionKeepsAmbiguousAndInvalidResponsesClosed(string defect,string code)
    {
        var logger=new CaptureLogger();using var rig=new OpenAiDictionaryTestRig(logger:logger);
        rig.Respond=(call,_)=>{
            if(call.IsCount)return Task.FromResult(rig.DefaultReply(call));
            var envelope=OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(rig.Fixture.QueryResult));
            var output=envelope["output"]!.AsArray();output[0]!["phase"]="final_answer";
            var commentary=output[0]!.DeepClone();commentary["phase"]="commentary";
            commentary["content"]![0]!["text"]="private-commentary-sentinel";
            switch(defect){
                case "commentary_only":output.Clear();break;
                case "unphased_with_commentary":output[0]!.AsObject().Remove("phase");break;
                case "two_finals":commentary["phase"]="final_answer";break;
                case "unknown_phase":commentary["phase"]="private-phase-sentinel";break;
                case "numeric_phase":commentary["phase"]=1;break;
                case "unfinished_commentary":commentary["status"]="in_progress";break;
                case "refusal_commentary":commentary["content"]![0]!["type"]="refusal";break;
            }
            output.Add(commentary);return Task.FromResult(OpenAiDictionaryTestRig.Reply(envelope.ToJsonString()));
        };
        var error=await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(code,error.ReasonCode);Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
        Assert.DoesNotContain("sentinel",Assert.Single(logger.Events));Assert.Equal(2,rig.Calls.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedAnswerMayAppearBeforeOrAfterReasoningMetadata(bool reasoningFirst)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var envelope = OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(rig.Fixture.QueryResult));
            var reasoning = new JsonObject { ["type"] = "reasoning", ["id"] = "synthetic-reasoning", ["summary"] = new JsonArray() };
            envelope["output"]!.AsArray().Insert(reasoningFirst ? 0 : 1, reasoning);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(envelope.ToJsonString()));
        };
        var result = await rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!);
        Assert.Equal("completed", result.Status); Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Theory]
    [InlineData("incomplete", "incomplete_provider_response")]
    [InlineData("no_answer", "incomplete_provider_response")]
    [InlineData("two_answers", "incomplete_provider_response")]
    [InlineData("tool", "unexpected_provider_output")]
    [InlineData("unfinished_reasoning", "unexpected_provider_output")]
    [InlineData("bad_reasoning_status", "unexpected_provider_output")]
    [InlineData("unfinished_message", "unexpected_provider_output")]
    public async Task RealIncompleteAmbiguousAndUnsupportedOutputsStillRejectAfterSettling(string defect, string code)
    {
        using var rig = new OpenAiDictionaryTestRig();
        rig.Respond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var envelope = OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(rig.Fixture.QueryResult));
            var output = envelope["output"]!.AsArray();
            switch (defect)
            {
                case "incomplete": envelope["status"] = "incomplete"; envelope["incomplete_details"] = new JsonObject { ["reason"] = "max_output_tokens" }; break;
                case "no_answer": output.Clear(); break;
                case "two_answers": output.Add(output[0]!.DeepClone()); break;
                case "tool": output.Add(new JsonObject { ["type"] = "function_call", ["arguments"] = "private-untrusted-content" }); break;
                case "unfinished_reasoning": output.Insert(0, new JsonObject { ["type"] = "reasoning", ["status"] = "in_progress" }); break;
                case "bad_reasoning_status": output.Insert(0, new JsonObject { ["type"] = "reasoning", ["status"] = 1 }); break;
                case "unfinished_message": output[0]!["status"] = "incomplete"; break;
            }
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(envelope.ToJsonString()));
        };
        var error = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        Assert.Equal(code, error.ReasonCode); Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
        Assert.Equal(2, rig.Calls.Count);
        if (defect == "incomplete")
        { Assert.Equal("incomplete", error.Data["ProviderStatus"]); Assert.Equal("max_output_tokens", error.Data["IncompleteReason"]); }
    }

    [Fact]
    public async Task UnknownProviderMetadataCannotLeakIntoConsoleDiagnostics()
    {
        var logger = new CaptureLogger(); using var rig = new OpenAiDictionaryTestRig(logger: logger);
        rig.Respond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var envelope = OpenAiDictionaryTestRig.Envelope("private-payload-sentinel");
            envelope["status"] = "private-status-sentinel";
            envelope["incomplete_details"] = new JsonObject { ["reason"] = "private-reason-sentinel" };
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(envelope.ToJsonString()));
        };
        await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ResolveAsync(rig.Fixture.QueryRequest!));
        var log = Assert.Single(logger.Events);
        Assert.Contains("ProviderStatus=unknown", log); Assert.Contains("IncompleteReason=unknown", log);
        Assert.DoesNotContain("sentinel", log); Assert.DoesNotContain("synthetic-test-credential", log);
    }

    private static DictionaryVerbResolutionRequest HabeRequest() => new("habe", "de", "de", "en", "de-verb-v1");

    [Fact]
    public async Task OwnerUncertaintyRemainsAnAbstentionWithoutQualityOrInventedMapping()
    {
        var logger=new CaptureLogger();using var rig=new OpenAiDictionaryTestRig(logger:logger);
        var request=new DictionaryVerbOwnerResolutionRequest("synthetic_surface","de","de","en","de-verb-v1");
        var candidate=new DictionaryVerbResolutionResult(request.SchemaVersion,request.Stage,"uncertain",null,[],"insufficient_confidence");
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        var scope=new DictionaryAiWorkScope(request.Stage,request.SchemaVersion,"de-verb-v1",request.QueryText,"de","de","en",null);
        var work=new DictionaryAiStageWork(scope,(await rig.Authorizer.GetPermitAsync(scope))!,request,null);
        var error=await Assert.ThrowsAsync<DictionaryAiProviderException>(()=>rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal("insufficient_confidence",error.ReasonCode);Assert.Null(work.CoreQualityApproval);
        Assert.Contains("FailureKind=linguistic_uncertainty",Assert.Single(logger.Events));
        Assert.Equal(2,rig.Calls.Count);Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }
    private static DictionaryVerbResolutionResult HabeResult() => new(DictionaryLazyContract.ResolutionSchema, "query_resolution", "completed",
        new("word", [new("owner_1", "haben", "verb", "word", "simple", "inflected_form",
            new("habe", "finite", "indicative", "present", "first", "singular")),
            new("owner_2", "haben", "verb", "word", "simple", "inflected_form",
            new("habe", "finite", "subjunctive_i", "present", "first", "singular"))]), [], null);

    [Fact]
    public async Task HabeAnalysesUseExactContractMorphologyAndIndependentVerificationUnderConstrainedWire()
    {
        using var rig = new OpenAiDictionaryTestRig(); var request = HabeRequest(); var candidate = HabeResult();
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        var scope = new DictionaryAiWorkScope("query_resolution", request.SchemaVersion, "de-verb-v1", "habe", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        Assert.IsType<DictionaryVerbResolutionResult>(await rig.Provider.ExecuteLazyAsync(work, default));
        Assert.NotNull(work.CoreQualityApproval); Assert.Equal(4, rig.Calls.Count);
        Assert.All(rig.Provider.Usage, usage => Assert.True(usage.IsSettled));
        foreach (var call in rig.Calls.Where(c => !c.IsQuality))
        {
            var body = JsonNode.Parse(call.Body)!; var schema = body["text"]!["format"]!["schema"]!;
            var definitions = schema["$defs"]!.AsObject().Select(p => p.Value!).ToArray();
            var form = Assert.Single(definitions, d => d["properties"]?["formText"] is not null)["properties"]!;
            JsonNode Nonnull(JsonNode property) => property["anyOf"]?.AsArray().First(p => p?["type"]?.GetValue<string>() != "null") ?? property;
            Assert.Contains("\"first\"", Nonnull(form["person"]!).ToJsonString());
            Assert.DoesNotContain("1sg", Nonnull(form["person"]!).ToJsonString());
            Assert.Contains("subjunctive_i", Nonnull(form["mood"]!).ToJsonString());
            Assert.Equal(64, form["formType"]!["maxLength"]!.GetValue<int>());
            var owner = Assert.Single(definitions, d => d["properties"]?["lemma"] is not null)["properties"]!;
            Assert.Equal("^[a-zA-Z][a-zA-Z0-9_.-]*$", owner["reference"]!["pattern"]!.GetValue<string>());
            Assert.Equal(new[] { "verb" }, owner["partOfSpeechCode"]!["enum"]!.AsArray().Select(p => p!.GetValue<string>()));
            var data = Assert.Single(definitions, d => d["properties"]?["candidates"] is not null)["properties"]!;
            Assert.Equal(1, data["candidates"]!["minItems"]!.GetValue<int>());
            Assert.Contains("Never use 1, 1sg", body["instructions"]!.GetValue<string>());
        }
    }

    [Theory]
    [InlineData("reference", "resolution_reference")]
    [InlineData("person", "resolution_morphology")]
    [InlineData("binding", "resolution_query_binding")]
    [InlineData("duplicate", "resolution_duplicate_analysis")]
    public void InvalidIdentityKeepsRejectingWithASafeSpecificRule(string defect, string rule)
    {
        var result = HabeResult(); var owner = result.Data!.Candidates[0];
        var owners = defect switch
        {
            "reference" => new[] { owner with { Reference = "not a reference" } },
            "person" => new[] { owner with { MatchedForm = owner.MatchedForm! with { Person = "1sg" } } },
            "binding" => new[] { owner with { MatchType = "headword", MatchedForm = null } },
            _ => new[] { owner, owner with { Reference = "owner_2" } }
        };
        var error = Assert.Throws<DictionaryAiContractException>(() => DictionaryLazyContract.ValidateResult(HabeRequest(),
            result with { Data = result.Data with { Candidates = owners } }));
        Assert.Equal(rule, error.ValidationRule); Assert.DoesNotContain("habe", error.Message);
    }

    [Fact]
    public async Task RejectedIdentityLogsTheSpecificRuleWithoutCandidateText()
    {
        var logger = new CaptureLogger(); using var rig = new OpenAiDictionaryTestRig(logger: logger);
        var request = HabeRequest(); var candidate = HabeResult();
        candidate = candidate with { Data = candidate.Data! with
            { Candidates = [candidate.Data.Candidates[0] with { MatchType = "headword", MatchedForm = null }] } };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        var scope = new DictionaryAiWorkScope("query_resolution", request.SchemaVersion, "de-verb-v1", "habe", "de", "de", "en", null);
        var work = new DictionaryAiStageWork(scope, (await rig.Authorizer.GetPermitAsync(scope))!, request, null);
        await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        var message = Assert.Single(logger.Events);
        Assert.Contains("ValidationRule=resolution_query_binding", message);
        Assert.DoesNotContain("haben", message); Assert.Null(work.CoreQualityApproval);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    private sealed class CaptureLogger : ILogger<OpenAiDictionaryProvider>
    {
        internal readonly List<string> Events = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { Assert.Null(exception); Events.Add(formatter(state, exception)); }
    }
}
