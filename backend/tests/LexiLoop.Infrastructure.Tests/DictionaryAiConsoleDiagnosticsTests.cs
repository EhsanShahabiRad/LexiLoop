using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryAiConsoleDiagnosticsTests
{
    private static DictionaryVerbCoreRequest Request() => new("machen", "de", "de", "en", "de-verb-v1",
        "page_2", 2, [new("lexeme_1", "machen", "simple", [])]);

    private static DictionaryVerbCoreResult Candidate() => new(DictionaryLazyContract.CoreSchema, "query_resolution", "completed",
        new("word", [new("new_owner", "lexeme_1", "machen", "verb", "word", "simple", "headword", null,
            [new("new_sense", null, "eine Handlung ausführen", null, null, null,
                [new("do", null, null, null)])])], "exhausted"), [], null);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedQualityLogsSafeReasonsWithoutApprovingOrChangingBilling(bool loggerThrows)
    {
        var logger = new CaptureLogger { Throw = loggerThrows };
        using var rig = new OpenAiDictionaryTestRig(logger: logger);
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(Candidate())).ToJsonString()));
        rig.QualityRespond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var input = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(
                System.Text.Json.Nodes.JsonNode.Parse(call.Body)!["input"]!.GetValue<string>(), OpenAiDictionaryTestRig.JsonOptions)!;
            var result = new DictionaryAiCoreQualityResult(input.SchemaVersion, input.Stage, "completed",
                new(input.Candidates.Select(item => new DictionaryAiCoreQualityAssessment(item.Reference, "reject",
                    ["unsupported_meaning"], "private-reviewer-summary")).ToArray()), [], null);
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(result)).ToJsonString()));
        };
        var work = await rig.WorkAsync(Request());
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal("no_supported_result", failure.ReasonCode);
        Assert.Null(work.CoreQualityApproval);
        Assert.Equal(4, rig.Calls.Count);
        Assert.All(rig.Provider.Usage, usage => Assert.True(usage.IsSettled));
        Assert.Equal(2, rig.Provider.Usage.Count);
        if (loggerThrows) return;
        var quality = Assert.Single(logger.Events, item => item.Message.Contains("quality requires review"));
        Assert.Contains("Rejected=2", quality.Message);
        Assert.Contains("unsupported_meaning", quality.Message);
        Assert.Contains(work.Permit.WorkItemId.ToString(), quality.Message);
        Assert.All(logger.Events, item =>
        {
            Assert.Equal(LogLevel.Warning, item.Level);
            Assert.Null(item.Exception);
            Assert.DoesNotContain("private-reviewer-summary", item.Message);
            Assert.DoesNotContain("eine Handlung", item.Message);
            Assert.DoesNotContain("synthetic-test-credential", item.Message);
        });
    }

    [Fact]
    public async Task MissingV3DefinitionLogsCoverageRuleWithoutSendingAnIndependentVerifier()
    {
        var logger=new CaptureLogger();using var rig=new OpenAiDictionaryTestRig(logger:logger);
        var candidate=TranslationDefinitionTests.Core();
        candidate=candidate with{TranslationDefinitions=candidate.TranslationDefinitions.Skip(1).ToArray()};
        rig.Respond=(call,_)=>Task.FromResult(call.IsCount?rig.DefaultReply(call):
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        var work=await rig.WorkAsync(TranslationDefinitionTests.CoreRequest());
        var error=await Assert.ThrowsAsync<DictionaryAiContractException>(()=>rig.Provider.ExecuteLazyAsync(work,default));
        Assert.Equal("translation_definition_count",error.ValidationRule);
        var entry=Assert.Single(logger.Events);
        Assert.Contains("ValidationRule=translation_definition_count",entry.Message);
        Assert.Contains("Phase=validate_lazy_candidate",entry.Message);
        Assert.Contains("BillingSettled=True",entry.Message);
        Assert.DoesNotContain("synthetic-test-credential",entry.Message);
        Assert.Null(entry.Exception);Assert.Null(work.CoreQualityApproval);
        Assert.Equal(2,rig.Calls.Count);Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    [Fact]
    public async Task InvalidLazyCandidateReportsValidationPhaseAfterSettledGeneration()
    {
        var logger = new CaptureLogger();
        using var rig = new OpenAiDictionaryTestRig(logger: logger);
        var candidate = Candidate();
        candidate = candidate with { Data = candidate.Data! with
            { Candidates = [candidate.Data.Candidates[0] with { Senses = [] }] } };
        rig.Respond = (call, _) => Task.FromResult(call.IsCount ? rig.DefaultReply(call) :
            OpenAiDictionaryTestRig.Reply(OpenAiDictionaryTestRig.Envelope(OpenAiDictionaryTestRig.Json(candidate)).ToJsonString()));
        var work = await rig.WorkAsync(Request());
        await Assert.ThrowsAsync<DictionaryAiContractException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        var entry = Assert.Single(logger.Events);
        Assert.Contains("Phase=validate_lazy_candidate", entry.Message);
        Assert.Contains("FailureKind=invalid_candidate", entry.Message);
        Assert.Contains("BillingSettled=True", entry.Message);
        Assert.Contains(DictionaryLazyContract.CoreSchema, entry.Message);
        Assert.Null(entry.Exception);
        Assert.Equal(2, rig.Calls.Count);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
        Assert.Null(work.CoreQualityApproval);
    }

    [Fact]
    public async Task PayloadFailureLogsItsPhaseAndSafeCodeWithoutDumpingProviderText()
    {
        var logger = new CaptureLogger();
        using var rig = new OpenAiDictionaryTestRig(logger: logger);
        rig.Respond = (call, _) =>
        {
            if (call.IsCount) return Task.FromResult(rig.DefaultReply(call));
            var reply = OpenAiDictionaryTestRig.Envelope("private-provider-payload");
            reply["status"] = "incomplete";
            return Task.FromResult(OpenAiDictionaryTestRig.Reply(reply.ToJsonString()));
        };
        var work = await rig.WorkAsync(Request());
        var failure = await Assert.ThrowsAsync<DictionaryAiProviderException>(() => rig.Provider.ExecuteLazyAsync(work, default));
        Assert.Equal("incomplete_provider_response", failure.ReasonCode);
        var entry = Assert.Single(logger.Events);
        Assert.Contains("Phase=read_payload", entry.Message);
        Assert.Contains("ReasonCode=incomplete_provider_response", entry.Message);
        Assert.DoesNotContain("private-provider-payload", entry.Message);
        Assert.Null(entry.Exception);
        Assert.True(Assert.Single(rig.Provider.Usage).IsSettled);
    }

    private sealed class CaptureLogger : ILogger<OpenAiDictionaryProvider>
    {
        internal bool Throw;
        internal readonly List<(LogLevel Level, string Message, Exception? Exception)> Events = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (Throw) throw new InvalidOperationException("synthetic logger failure");
            Events.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
