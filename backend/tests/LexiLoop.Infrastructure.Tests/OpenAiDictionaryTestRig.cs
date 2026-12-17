using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Tests;

internal sealed class OpenAiDictionaryTestRig : IDisposable
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    internal readonly DictionaryAiStageBatch Fixture = Batch();
    internal readonly TestClock Clock;
    internal readonly TestAuthorizer Authorizer;
    internal readonly OpenAiDictionaryCallLimiter Limiter;
    internal readonly OpenAiDictionaryProvider Provider;
    internal readonly List<CapturedRequest> Calls = [];
    internal Func<CapturedRequest, CancellationToken, Task<HttpResponseMessage>>? Respond;
    internal Func<CapturedRequest, CancellationToken, Task<HttpResponseMessage>>? QualityRespond;
    internal Func<string?> Credential;
    internal int CredentialReads;
    private readonly OpenAiDictionaryTransport transport;

    internal OpenAiDictionaryTestRig(bool enabled = true, TestClock? clock = null,
        OpenAiDictionaryCallLimiter? limiter = null, bool withAuthorizer = true,
        ILogger<OpenAiDictionaryProvider>? logger = null, bool enforceCostLimits = true,
        OpenAiDictionaryModels? models = null, OpenAiDictionaryRunBudget? runBudget = null)
    {
        Clock = clock ?? new();
        Authorizer = new(Clock);
        Limiter = limiter ?? new(Clock);
        Credential = () => "synthetic-test-credential";
        transport = new(new HttpClient(new Handler(HandleAsync)), () =>
        {
            CredentialReads++;
            return Credential();
        });
        Provider = new(transport, Limiter, withAuthorizer ? [Authorizer] : [], enabled, Clock,
            enforceCostLimits: enforceCostLimits, logger: logger, models: models, runBudget: runBudget);
    }

    private async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken token)
    {
        var captured = new CapturedRequest(request.RequestUri!.AbsoluteUri,
            await request.Content!.ReadAsStringAsync(token), request.Headers.Authorization?.Scheme);
        lock (Calls)
        {
            Calls.Add(captured);
        }

        var reply = captured.IsQuality
            ? QualityRespond is null ? DefaultQualityReply(captured) : await QualityRespond(captured, token)
            : Respond is null ? DefaultReply(captured) : await Respond(captured, token);
        return await MatchRequestedModelAsync(reply, captured, token);
    }

    internal static async Task<HttpResponseMessage> MatchRequestedModelAsync(HttpResponseMessage reply,
        CapturedRequest captured, CancellationToken token)
    {
        var text = await reply.Content.ReadAsStringAsync(token);
        if (text.Contains("synthetic-selected-model", StringComparison.Ordinal))
        {
            var envelope = JsonNode.Parse(text)!;
            if (envelope["model"]?.GetValue<string>() == "synthetic-selected-model")
            {
                envelope["model"] = JsonNode.Parse(captured.Body)!["model"]!.DeepClone();
                reply.Content.Dispose();
                reply.Content = new StringContent(envelope.ToJsonString(), Encoding.UTF8, "application/json");
            }
        }
        return reply;
    }

    internal async Task<DictionaryAiStageWork> WorkAsync(object request)
    {
        var work = DictionaryAiTestWork.Create(request);
        return work with { Permit = (await Authorizer.GetPermitAsync(work.Scope))! };
    }

    internal HttpResponseMessage DefaultQualityReply(CapturedRequest call)
    {
        if (call.IsCount) return DefaultReply(call);
        var request = JsonSerializer.Deserialize<DictionaryAiCoreQualityRequest>(
            call.InputText, JsonOptions)!;
        var result = new DictionaryAiCoreQualityResult(request.SchemaVersion, request.Stage, "completed",
            new(request.Candidates.Select(item => new DictionaryAiCoreQualityAssessment(item.Reference, "pass", [], null)).ToArray()), [], null);
        return Reply(Envelope(JsonSerializer.Serialize(result, JsonOptions)).ToJsonString());
    }

    internal HttpResponseMessage DefaultReply(CapturedRequest call)
    {
        if (call.IsCount)
        {
            return Reply("""{"object":"response.input_tokens","input_tokens":100}""");
        }

        var stage = JsonNode.Parse(call.InputText)!["stage"]!.GetValue<string>();
        object result = stage switch
        {
            "query_resolution" => Fixture.QueryResult!,
            "sense_inventory" => Fixture.SenseResult,
            "translation_completion" => Fixture.TranslationResult,
            "grammar_morphology" => Fixture.GrammarResult,
            "lexical_relations" => Fixture.RelationsResult,
            "pronunciation" => Fixture.PronunciationResult,
            _ => throw new InvalidOperationException()
        };
        return Reply(Envelope(JsonSerializer.Serialize(result, result.GetType(), JsonOptions)).ToJsonString());
    }

    internal static JsonObject Envelope(string payload, int input = 100, int output = 10,
        string model = "synthetic-selected-model") => new()
    {
        ["model"] = model,
        ["status"] = "completed",
        ["error"] = null,
        ["incomplete_details"] = null,
        ["output"] = new JsonArray(new JsonObject
        {
            ["type"] = "message", ["role"] = "assistant", ["status"] = "completed",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = payload })
        }),
        ["usage"] = new JsonObject
        {
            ["input_tokens"] = input, ["output_tokens"] = output,
            ["total_tokens"] = input + output,
            ["output_tokens_details"] = new JsonObject { ["reasoning_tokens"] = 0 }
        }
    };

    internal static HttpResponseMessage Reply(string body, int status = 200, int? retryAfter = null)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (retryAfter is not null)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfter.Value));
        }

        return response;
    }

    internal static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public void Dispose() => transport.Dispose();

    internal sealed record CapturedRequest(string Uri, string Body, string? AuthorizationScheme)
    {
        internal bool IsCount => Uri.EndsWith("/input_tokens", StringComparison.Ordinal);
        internal string InputText
        {
            get
            {
                var input = JsonNode.Parse(Body)!["input"]!;
                return input is JsonValue ? input.GetValue<string>()
                    : input.AsArray().Last(n => n!["role"]!.GetValue<string>() == "user")!["content"]!.GetValue<string>();
            }
        }
        internal bool IsQuality => JsonNode.Parse(InputText)!["schemaVersion"]!
            .GetValue<string>() is DictionaryAiCoreQualityContract.SchemaVersion or DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema;
    }

    internal sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        internal void Advance(int seconds) => now = now.AddSeconds(seconds);
    }

    internal sealed class TestAuthorizer(TestClock clock) : IDictionaryAiWorkAuthorizer, IDictionaryAiCoreQualityJournal
    {
        private readonly Dictionary<string, DictionaryAiWorkPermit> permits = [];
        internal int Calls;
        internal readonly List<(string Candidate, string? Verification)> QualityRecords = [];
        internal Action<object, DictionaryAiCoreQualityResult?>? QualityObserver;
        public Task RecordCoreQualityAsync(DictionaryAiStageWork work, object candidate,
            DictionaryAiCoreQualityResult? verification, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            QualityObserver?.Invoke(candidate, verification);
            QualityRecords.Add((DictionaryAiCoreQualityContract.Payload(candidate),
                verification is null ? null : DictionaryAiCoreQualityContract.Payload(verification)));
            return Task.CompletedTask;
        }
        internal Func<DictionaryAiWorkScope, int, DictionaryAiWorkPermit, DictionaryAiWorkPermit?>? Change;

        public ValueTask<DictionaryAiWorkPermit?> GetPermitAsync(DictionaryAiWorkScope scope,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (!permits.TryGetValue(scope.Stage, out var permit))
            {
                var now = clock.GetUtcNow().UtcDateTime;
                permit = new(Guid.NewGuid(), Guid.NewGuid(), now.AddSeconds(120), now.AddSeconds(180));
                permits.Add(scope.Stage, permit);
            }

            return ValueTask.FromResult(Change is null ? permit : Change(scope, Calls, permit));
        }
    }

    private sealed class Handler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => handle(request, cancellationToken);
    }

    internal static DictionaryAiStageBatch Batch()
    {
        var oldSense = new DictionaryAiSenseContext("sense_1", "sich bewegen", "de", null, null, null,
            [new("translation_1", "go", "en", null, null)]);
        var added = new DictionaryAiSenseContext("sense_2", "einen Ort verlassen", "de", null, null, null, []);
        var initial = new DictionaryAiEnrichmentContext("lexeme_1", "gehen", "verb", "word", [oldSense]);
        var after = initial with { Senses = [oldSense, added] };
        var context = new DictionaryAiComponentContext("lexeme_1", "gehen", "verb", "word",
            after.Senses.Select(sense => new DictionaryAiComponentSense(sense.Reference, sense.DefinitionText,
                sense.DefinitionLanguage, sense.UsageNote, sense.RegisterLabel, sense.DomainLabel)).ToArray());
        return new(
            new("going", "en", "de", "en", "de-verb-v1", []),
            new(DictionaryAiQueryResolutionContract.SchemaVersion, "query_resolution", "completed",
                new("word", [new("gehen", "verb", "word", "reference_translation", "going")]), [], null),
            new("going", "en", "de", "en", "de-verb-v1", initial),
            new(DictionaryAiEnrichmentContract.SenseInventorySchemaVersion, "sense_inventory", "completed",
                new(["sense_1"], [new("einen Ort verlassen", "de", null, null, null)]), [], null),
            new("going", "en", "de", "en", "de-verb-v1", after),
            new(DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion, "translation_completion", "completed",
                new(["translation_1"], [new("sense_2", "leave", "en", null, null, null)]), [], null),
            new("going", "en", "de", "en", "de-verb-v1",
                new(context, [new("form_1", new("geht", "present", null, null, null, null))],
                    [new("profile_1", "verb", new([], [], [], []))])),
            new(DictionaryAiGrammarContract.SchemaVersion, "grammar_morphology", "completed",
                new(["form_1"], ["profile_1"], [new("ging", "preterite", null, null, null, null)],
                    new([new("conjugation_class", "known", ["strong"], null)], [], [], [])), [], null),
            new("going", "en", "de", "en", "de-verb-v1", new(context, [])),
            new(DictionaryAiLexicalRelationsContract.SchemaVersion, "lexical_relations", "completed",
                new([
                    new("sense_1", "synonym", "assessed", [], [new("laufen", "de", null, null)]),
                    new("sense_1", "antonym", "assessed", [], []),
                    new("sense_2", "synonym", "assessed", [], []),
                    new("sense_2", "antonym", "assessed", [], [])
                ]), [], null),
            new("going", "en", "de", "en", "de-verb-v1",
                new(context, [new("form_1", "geht"), new("form_2", "ging")], [])),
            new(DictionaryAiPronunciationContract.SchemaVersion, "pronunciation", "completed",
                new([], [new(null, "gehen", "de", "[ˈɡeːən]", null, null, null)]), [], null));
    }

}
