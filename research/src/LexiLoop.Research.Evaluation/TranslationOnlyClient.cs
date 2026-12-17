using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Research.Evaluation;

// This producer has no database, identity resolver, verifier or canonical persistence dependency.
public sealed class TranslationOnlyClient(HttpClient http, Func<string?> keyAccessor,
    BenchmarkModelProfile profile, BenchmarkLedger ledger, TranslationOnlyStore store)
{
    public List<TranslationAttempt> Attempts { get; } = [];
    public double StructuralValidationMs { get; private set; }
    public TranslationList? LastOutput { get; private set; }
    private readonly HashSet<Guid> dispatched = [];

    public async Task<TranslationList> GenerateAsync(TranslationOnlyIdentity identity, CancellationToken token)
    {
        LastOutput = null; StructuralValidationMs = 0;
        ledger.EnsureOpen();
        var body = TranslationOnlyContract.Request(identity.CanonicalInfinitive, profile);
        var key = keyAccessor();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Any(char.IsWhiteSpace))
            throw new BenchmarkException("provider_not_configured");
        var countId = Guid.NewGuid(); var countArchiveBefore = store.ArchivalMs; var countWatch = Stopwatch.StartNew(); int input;
        try
        {
            using var count = await SendAsync(countId, identity.Id, "count", body, key, token);
            if (count.RootElement.GetProperty("object").GetString() != "response.input_tokens")
                throw new BenchmarkException("invalid_count_response");
            input = count.RootElement.GetProperty("input_tokens").GetInt32();
            if (input is < 1 or > 4096) throw new BenchmarkException("input_token_limit");
            await Record(new(countId, identity.Id, "count", profile.Model, "settled", Math.Max(0, countWatch.Elapsed.TotalMilliseconds - (store.ArchivalMs - countArchiveBefore)),
                0, 0, 0, 0, input, 0, 0));
        }
        catch
        {
            if (!Attempts.Any(a => a.Id == countId))
                await Record(new(countId, identity.Id, "count", profile.Model, "failed", Math.Max(0, countWatch.Elapsed.TotalMilliseconds - (store.ArchivalMs - countArchiveBefore)),
                    null, null, null, null, null, 0, 0, Dispatched: dispatched.Contains(countId)));
            ledger.Stop(); throw;
        }
        token.ThrowIfCancellationRequested();
        var reserved = ledger.Reserve(profile, input);
        var id = Guid.NewGuid(); var generationArchiveBefore = store.ArchivalMs; var watch = Stopwatch.StartNew(); var settled = false;
        body["max_output_tokens"] = profile.MaxOutputTokens; body["store"] = false; body["service_tier"] = "default";
        try
        {
            using var document = await SendAsync(id, identity.Id, "generation", body, key, token);
            var root = document.RootElement; var usage = root.GetProperty("usage");
            var actualInput = usage.GetProperty("input_tokens").GetInt32();
            var output = usage.GetProperty("output_tokens").GetInt32();
            var reasoning = usage.GetProperty("output_tokens_details").GetProperty("reasoning_tokens").GetInt32();
            var cached = usage.GetProperty("input_tokens_details").GetProperty("cached_tokens").GetInt32();
            var writes = usage.GetProperty("input_tokens_details").TryGetProperty("cache_write_tokens", out var w) ? w.GetInt32() : 0;
            if (root.GetProperty("model").GetString() != (profile.ResponseModel ?? profile.Model)
                || actualInput < 1 || actualInput > input * 2.5m || output < 0 || output > profile.MaxOutputTokens
                || reasoning < 0 || reasoning > output || cached < 0 || cached > actualInput || writes != 0
                || usage.GetProperty("total_tokens").GetInt32() != checked(actualInput + output)
                || cached > 0 && profile.CachedInputUsdPerMillion is null
                || root.TryGetProperty("service_tier", out var tier) && tier.GetString() != "default")
                throw new BenchmarkException("untrustworthy_usage");
            var cost = profile.Cost(actualInput - cached, output)
                + cached * (profile.CachedInputUsdPerMillion ?? 0) / 1000000m;
            ledger.Settle(reserved, cost); settled = true;
            await Record(new(id, identity.Id, "generation", profile.Model, "settled", Math.Max(0, watch.Elapsed.TotalMilliseconds - (store.ArchivalMs - generationArchiveBefore)),
                actualInput, output, reasoning, cached, input, reserved, cost, countId));
            var messages = root.GetProperty("output").EnumerateArray().Where(o => o.GetProperty("type").GetString() != "reasoning").ToArray();
            var final = messages.Where(o => !o.TryGetProperty("phase", out var phase) || phase.GetString() == "final_answer").ToArray();
            if (final.Length != 1 || messages.Any(o => o.GetProperty("type").GetString() != "message"))
                throw new BenchmarkException("invalid_provider_output");
            var content = final[0].GetProperty("content").EnumerateArray().ToArray();
            if (content.Length != 1 || content[0].GetProperty("type").GetString() != "output_text")
                throw new BenchmarkException("invalid_provider_output");
            var validate = Stopwatch.StartNew();
            LastOutput = TranslationList.Parse(identity.Id, content[0].GetProperty("text").GetString()!);
            StructuralValidationMs = validate.Elapsed.TotalMilliseconds;
            if (root.GetProperty("status").GetString() != "completed") throw new BenchmarkException("incomplete_provider_response");
            return LastOutput;
        }
        catch
        {
            if (!settled)
            {
                ledger.Stop();
                var sent = dispatched.Contains(id);
                if (!sent) ledger.Settle(reserved, 0);
                await Record(new(id, identity.Id, "generation", profile.Model, sent ? "unknown" : "failed_before_dispatch", Math.Max(0, watch.Elapsed.TotalMilliseconds - (store.ArchivalMs - generationArchiveBefore)),
                    null, null, null, null, input, reserved, sent ? null : 0, countId, Dispatched: sent));
            }
            throw;
        }
    }

    private async Task Record(TranslationAttempt attempt)
    {
        Attempts.Add(attempt);
        await store.SaveAsync(attempt.Id.ToString("N") + ".accounting.json", attempt);
    }
    private async Task<JsonDocument> SendAsync(Guid id, string observation, string kind, JsonObject body, string key, CancellationToken token)
    {
        // All archival time is separately measured and removed from the logical generation-stage timer.
        await store.SaveAsync(id.ToString("N") + ".request.json", new { id, observationId = observation, kind,
            endpoint = kind == "count" ? "/v1/responses/input_tokens" : "/v1/responses", body });
        using var request = new HttpRequestMessage(HttpMethod.Post,
            "https://api.openai.com/v1/" + (kind == "count" ? "responses/input_tokens" : "responses"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(profile.TimeoutSeconds));
        await store.SaveAsync(id.ToString("N") + ".dispatch.json", new { id, observationId = observation,
            kind, atUtc = DateTime.UtcNow, state = "dispatch_pending_terminal_evidence" });
        try
        {
            dispatched.Add(id);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream(); var bytes = new byte[8192]; int read;
            while ((read = await stream.ReadAsync(bytes, timeout.Token)) > 0)
            {
                if (buffer.Length + read > 1048576) throw new BenchmarkException("provider_response_size_limit");
                buffer.Write(bytes, 0, read);
            }
            // Error bodies can echo a credential;successful research output is preserved byte for byte.
            await store.SaveAsync(id.ToString("N") + ".response.json", new { id, observationId = observation,
                httpStatus = (int)response.StatusCode, errorBodyOmitted = !response.IsSuccessStatusCode,
                originalUtf8Base64 = response.IsSuccessStatusCode ? Convert.ToBase64String(buffer.ToArray()) : null });
            if (!response.IsSuccessStatusCode) throw new BenchmarkException("provider_http_failure");
            return JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 32 });
        }
        catch (Exception e)
        {
            await store.SaveAsync(id.ToString("N") + ".failure.json", new { id, observationId = observation,
                exceptionType = e.GetType().Name, noAutomaticRetry = true });
            throw;
        }
    }
}
