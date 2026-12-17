using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Research.Evaluation;

public sealed class BenchmarkDirectClient(HttpClient client, Func<string?> keyAccessor,
    BenchmarkModelProfile profile, BenchmarkLedger ledger)
{
    private readonly ConcurrentQueue<BenchmarkCall> calls = new();
    public IReadOnlyList<BenchmarkCall> Calls => calls.ToArray();
    public const string Instructions = "Resolve the query into German verb dictionary owners with English reference language. "
        + "Return common distinct senses, English translations and a separate English definition for each translation. "
        + "Include only infinitive and atomic forms exactly matching the German input query, with all valid grammatical slots. "
        + "Do not include unrelated conjugations, examples, personal data or commentary. Preserve separable/reflexive identities. "
        + "partOfSpeech must be verb. variant must use simple, separable_prefix_stress, inseparable_stem_stress or unknown. "
        + "English queries must return matching German verb owners. Use status completed and reasonCode null for supported owners. "
        + "Use status not_found and reasonCode not_found for no supported result; status uncertain and reasonCode insufficient_confidence "
        + "when unsure. Both require an empty owners array. "
        + "No reference answers or database content are supplied.";

    public async Task<BenchmarkAnswer> ResolveAsync(BenchmarkCase test, CancellationToken token)
    {
        profile.Validate(); ledger.EnsureOpen();
        var key = keyAccessor();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Any(char.IsWhiteSpace))
            throw new BenchmarkException("provider_not_configured");
        var body = new JsonObject
        {
            ["model"] = profile.Model, ["instructions"] = Instructions,
            ["input"] = JsonSerializer.Serialize(new { query = test.Query, queryLanguage = test.QueryLanguage,
                learningLanguage = "de", referenceLanguage = "en" }),
            ["text"] = new JsonObject { ["format"] = new JsonObject { ["type"] = "json_schema",
                ["name"] = "lexiloop_research_core_v1", ["strict"] = true, ["schema"] = Schema() } }
        };
        if (profile.ReasoningEffort is not null) body["reasoning"] = new JsonObject { ["effort"] = profile.ReasoningEffort };
        var countId = Guid.NewGuid(); var countWatch = Stopwatch.StartNew(); int input;
        try
        {
            using var counted = await SendAsync("responses/input_tokens", body, key, token);
            if (counted.RootElement.GetProperty("object").GetString() != "response.input_tokens")
                throw new BenchmarkException("invalid_count_response");
            input = counted.RootElement.GetProperty("input_tokens").GetInt32();
            if (input is < 1 or > 4096) throw new BenchmarkException("input_token_limit");
            calls.Enqueue(new(countId, "count", profile.Model, "settled", Ms(countWatch), 0, 0, 0, 0, 0, input, "query_resolution", "lexiloop_research_core_v1", "direct"));
        }
        catch (Exception error)
        {
            calls.Enqueue(new(countId, "count", profile.Model, "failed", Ms(countWatch), 0, 0, 0, 0, 0, null, "query_resolution", "lexiloop_research_core_v1", "direct")
                { HttpFailure = (error as BenchmarkException)?.HttpFailure }); throw;
        }
        var reserved = ledger.Reserve(profile, input);
        var id = Guid.NewGuid(); var watch = Stopwatch.StartNew(); var settled = false;
        body["max_output_tokens"] = profile.MaxOutputTokens; body["store"] = false; body["service_tier"] = "default";
        if (profile.SendPromptCacheOptions)
        {
            body["prompt_cache_options"] = new JsonObject { ["mode"] = "explicit" };
        }
        try
        {
            using var response = await SendAsync("responses", body, key, token);
            var root = response.RootElement;
            var usage = root.GetProperty("usage");
            var actualInput = usage.GetProperty("input_tokens").GetInt32();
            var output = usage.GetProperty("output_tokens").GetInt32();
            var reasoning = usage.GetProperty("output_tokens_details").GetProperty("reasoning_tokens").GetInt32();
            var cached = usage.GetProperty("input_tokens_details").GetProperty("cached_tokens").GetInt32();
            if (usage.GetProperty("total_tokens").GetInt32() != checked(actualInput + output))
                throw new BenchmarkException("untrustworthy_usage");
            if (root.GetProperty("model").GetString() != (profile.ResponseModel ?? profile.Model)
                || actualInput < 1 || actualInput > input * 2.5m || output < 0 || output > profile.MaxOutputTokens
                || reasoning < 0 || reasoning > output || cached != 0
                || usage.GetProperty("input_tokens_details").TryGetProperty("cache_write_tokens", out var writes) && writes.GetInt32() != 0
                || root.TryGetProperty("service_tier", out var tier) && tier.GetString() != "default")
                throw new BenchmarkException("untrustworthy_usage");
            var cost = profile.Cost(actualInput, output);
            ledger.Settle(reserved, cost); settled = true;
            calls.Enqueue(new(id, "generation", profile.Model, "settled", Ms(watch), actualInput, output, reasoning, reserved, cost, input, "query_resolution", "lexiloop_research_core_v1", "direct", CountCallId: countId));
            if (root.GetProperty("status").GetString() != "completed") throw new BenchmarkException("incomplete_provider_response");
            var messages = root.GetProperty("output").EnumerateArray().Where(o => o.GetProperty("type").GetString() != "reasoning").ToArray();
            var final = messages.Where(o => !o.TryGetProperty("phase", out var phase) || phase.GetString() == "final_answer").ToArray();
            if (final.Length != 1 || messages.Any(o => o.GetProperty("type").GetString() != "message"))
                throw new BenchmarkException("invalid_provider_output");
            var content = final[0].GetProperty("content").EnumerateArray().ToArray();
            if (content.Length != 1 || content[0].GetProperty("type").GetString() != "output_text")
                throw new BenchmarkException("invalid_provider_output");
            var payload = content[0].GetProperty("text").GetString()!;
            using var document = Parse(System.Text.Encoding.UTF8.GetBytes(payload));
            var value = document.RootElement.Deserialize<DirectAnswer>(BenchmarkProtocol.Json)
                ?? throw new BenchmarkException("invalid_answer");
            var answer = new BenchmarkAnswer(value.Owners);
            if (value.Status == "uncertain" && value.ReasonCode == "insufficient_confidence" && value.Owners.Count == 0)
                throw new BenchmarkException("insufficient_confidence");
            if (!(value.Status == "completed" && value.ReasonCode is null && value.Owners.Count > 0
                || value.Status == "not_found" && value.ReasonCode == "not_found" && value.Owners.Count == 0))
                throw new BenchmarkException("invalid_direct_status");
            BenchmarkValidation.Answer(answer); return answer;
        }
        catch (Exception error)
        {
            if (!settled)
            {
                calls.Enqueue(new(id, "generation", profile.Model, "unknown", Ms(watch), null, null, null, reserved, null, input, "query_resolution", "lexiloop_research_core_v1", "direct", CountCallId: countId)
                    { HttpFailure = (error as BenchmarkException)?.HttpFailure });
                ledger.Stop();
            }
            throw;
        }
    }

    private async Task<JsonDocument> SendAsync(string operation, JsonObject body, string key, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(profile.TimeoutSeconds));
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/" + operation);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new BenchmarkException("provider_http_failure")
                { HttpFailure = await ReadHttpFailureAsync(response, timeout.Token) };
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream(); var bytes = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(bytes, timeout.Token)) > 0)
        {
            if (buffer.Length + read > 1048576) throw new BenchmarkException("response_size_limit");
            buffer.Write(bytes, 0, read);
        }
        return Parse(buffer.ToArray());
    }
    private static async Task<BenchmarkHttpFailure> ReadHttpFailureAsync(HttpResponseMessage response, CancellationToken token)
    {
        var status = (int)response.StatusCode;
        if (response.Content.Headers.ContentLength is > 16384) return new(status);
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(token);
        limited.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
            var bytes = new byte[16384]; var total = 0;
            while (total < bytes.Length)
            {
                var read = await stream.ReadAsync(bytes.AsMemory(total), limited.Token);
                if (read == 0) break;
                total += read;
            }
            using var document = JsonDocument.Parse(bytes.AsMemory(0, total), new JsonDocumentOptions { MaxDepth = 8 });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
                return new(status);
            string? Safe(string name)
            {
                if (!error.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
                return value.GetString() is "insufficient_quota" or "rate_limit_exceeded" or "server_error"
                    or "invalid_request_error" or "authentication_error" or "permission_error" or "invalid_api_key"
                    or "model_not_found" or "billing_hard_limit_reached" or "context_length_exceeded"
                    or "requests" or "tokens" ? value.GetString() : null;
            }
            return new(status, Safe("code"), Safe("type"));
        }
        catch (Exception error) when (error is JsonException or OperationCanceledException or IOException or HttpRequestException)
        {
            return new(status);
        }
    }

    private static JsonDocument Parse(byte[] bytes)
    {
        var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        try { Check(doc.RootElement); return doc; } catch { doc.Dispose(); throw; }
        static void Check(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in value.EnumerateObject())
                { if (!names.Add(p.Name)) throw new BenchmarkException("duplicate_json_property"); Check(p.Value); }
            }
            else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) Check(item);
        }
    }
    private static decimal Ms(Stopwatch watch) => (decimal)watch.Elapsed.TotalMilliseconds;
    public static JsonObject Schema()
    {
        static JsonObject Text(bool nullable = false) => nullable
            ? new() { ["type"] = new JsonArray("string", "null") } : new() { ["type"] = "string" };
        static JsonObject Array(JsonObject item) => new() { ["type"] = "array", ["items"] = item };
        static JsonObject Object(params (string Name, JsonObject Value)[] fields)
        {
            var properties = new JsonObject(); var required = new JsonArray();
            foreach (var f in fields) { properties[f.Name] = f.Value; required.Add(f.Name); }
            return new() { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false };
        }
        return Object(("status", new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("completed", "not_found", "uncertain") }),
            ("reasonCode", Text(true)), ("owners", Array(Object(("lemma", Text()),
            ("variant", new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("simple", "separable_prefix_stress", "inseparable_stem_stress", "unknown") }),
            ("partOfSpeech", new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("verb") }),
            ("senses", Array(Object(("sourceDefinition", Text(true)), ("translations", Array(Object(("text", Text()), ("definition", Text(true)))))))),
            ("forms", Array(Object(("text", Text()), ("type", Text()), ("mood", Text(true)), ("tense", Text(true)),
                ("person", Text(true)), ("number", Text(true)))))))));
    }
    private sealed record DirectAnswer(string Status, string? ReasonCode, IReadOnlyList<BenchmarkOwner> Owners);
}
