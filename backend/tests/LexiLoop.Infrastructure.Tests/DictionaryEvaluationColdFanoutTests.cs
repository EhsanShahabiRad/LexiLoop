using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.DictionaryEvaluation;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Evaluation;
using Microsoft.Extensions.DependencyInjection;
using static LexiLoop.Infrastructure.Tests.OpenAiDictionaryTestRig;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryEvaluationColdFanoutTests
{
    [DictionaryPostgresTheory]
    [InlineData("R01")]
    [InlineData("R02")]
    [InlineData("R03")]
    public async Task FiveValidColdCandidatesCannotFinishWithinTheExistingCallWindow(string caseId)
    {
        var reference = SyntheticEvaluationReference.Create();
        var test = reference.Cases.Single(item => item.Id == caseId);
        var database = await DictionaryEvaluationDatabase.CreateAsync();
        var target = await database.CreateSnapshotAsync(reference, test, "cold", DateTime.UtcNow);
        var calls = 0;
        using var transport = new OpenAiDictionaryTransport(new HttpClient(new Handler(async request =>
        {
            calls++;
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (request.RequestUri!.AbsolutePath.EndsWith("/input_tokens"))
                return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
            using var context = JsonDocument.Parse(body.RootElement.GetProperty("input").GetString()!);
            var root = context.RootElement;
            var stage = root.GetProperty("stage").GetString()!;
            var schema = root.GetProperty("schemaVersion").GetString()!;
            object output;
            if (stage == "query_resolution")
            {
                var lemmas = new[] { "gehen", "fahren", "fliegen", "reisen", "führen" };
                output = new DictionaryAiIdentityQueryResult(schema, stage, "completed",
                    new("word", lemmas.Select((lemma, index) => new DictionaryAiIdentityCandidate(lemma, "verb", "word",
                        "reference_translation", test.Request!.Text, "candidate_" + index, null,
                        new(DictionaryAiLexicalIdentity.Profile, "simple"))).ToArray()), [], null);
            }
            else if (stage == "sense_inventory")
            {
                var data = root.GetProperty("existingData");
                output = new DictionaryAiSenseInventoryResult(schema, stage, "completed",
                    new([], [new("synthetic sense " + data.GetProperty("lemma").GetString(), "de", null, null, null)]), [], null);
            }
            else if (stage == "translation_completion")
            {
                var data = root.GetProperty("existingData");
                output = new DictionaryAiTranslationCompletionResult(schema, stage, "completed",
                    new([], data.GetProperty("senses").EnumerateArray().Select(sense => new DictionaryAiNewTranslation(
                        sense.GetProperty("reference").GetString()!, "go", "en", null, null,
                        new("go", "verb", "word", [new("going", "present_participle"), new("went", "preterite")]))).ToArray()), [], null);
            }
            else throw new InvalidOperationException("The cold-core proof must not dispatch optional work.");
            return Reply(Envelope(JsonSerializer.Serialize(output, output.GetType(), JsonOptions)).ToJsonString());
        })), () => "synthetic-test-credential");
        var budget = new OpenAiDictionaryRunBudget(1);
        using var services = EvaluationCommand.BuildServices(target, budget, new(), transport);
        using var scope = services.CreateScope();
        var response = await scope.ServiceProvider.GetRequiredService<IDictionaryResolutionService>().ResolveAsync(test.Request);
        var usage = scope.ServiceProvider.GetRequiredService<OpenAiDictionaryProvider>().Usage;
        Assert.Equal("unavailable", response.Status);
        Assert.Empty(response.Matches);
        Assert.Equal(20, calls);
        Assert.Equal(10, usage.Count);
        Assert.Equal(5, usage.Count(item => item.Stage == "sense_inventory"));
        Assert.Equal(4, usage.Count(item => item.Stage == "translation_completion"));
        Assert.All(usage, item => Assert.True(item.IsSettled));
        Assert.Equal(0, budget.Current.UnknownReservations);
        Assert.Equal(0, await target.PersonalRowsAsync(default));
        Assert.False(DictionaryEvaluationFeasibility.ColdQuery(5).Feasible);
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request);
    }
}

