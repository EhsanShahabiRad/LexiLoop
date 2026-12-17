using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LexiLoop.Research.Evaluation;

// Opt-in research evidence. Never archives headers, credentials or unrestricted error bodies.
public sealed class BenchmarkEvidenceArchive
{
    public const string Version = "lexiloop-benchmark-wire-evidence-v1";
    private readonly string directory;
    private readonly object sync = new();
    private string? arm;
    private string? trial;
    private string? snapshot;
    public BenchmarkEvidenceArchive(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(this.directory);
    }
    public void BeginTrial(string arm, string snapshot, string trial)
    {
        if (!BenchmarkProtocol.Arms.Contains(arm) || !BenchmarkValidation.Id(snapshot)
            || !BenchmarkValidation.Id(trial)) throw new BenchmarkException("invalid_evidence_trial");
        lock (sync) { this.arm = arm; this.snapshot = snapshot; this.trial = trial; }
    }
    public HttpMessageHandler Wrap(HttpMessageHandler transport) => new Capture(this, transport);
    private object Binding()
    {
        lock (sync) return trial is null ? throw new BenchmarkException("evidence_trial_required")
            : new { arm, snapshot, trialId = trial };
    }
    private async Task Save(Guid id, string phase, object value)
    {
        await using var stream = new FileStream(Path.Combine(directory, id.ToString("N") + "." + phase + ".json"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(stream, value, BenchmarkProtocol.Json);
        await stream.FlushAsync(); stream.Flush(true);
    }
    private static JsonNode? SafeJson(string text)
    {
        if (text.Length > 1_048_576) throw new BenchmarkException("evidence_payload_too_large");
        JsonNode? node;
        try { node = JsonNode.Parse(text); }
        catch (JsonException)
        {
            // Preserve caller behavior without retaining an unrestricted malformed body.
            return new JsonObject { ["unavailableMalformedJson"] = true, ["characterCount"] = text.Length };
        }
        void Redact(JsonNode? n)
        {
            if (n is JsonObject obj)
                foreach (var k in obj.Select(x => x.Key).ToArray())
                {
                    if (Regex.IsMatch(k, "^(authorization|api[_-]?key|access[_-]?token|password|secret|connectionstring)$", RegexOptions.IgnoreCase))
                        obj[k] = "[REDACTED_SECRET]";
                    else if (obj[k] is JsonValue v && v.TryGetValue<string>(out var s)) obj[k] = RedactText(s);
                    else Redact(obj[k]);
                }
            else if (n is JsonArray a)
                for (var i = 0; i < a.Count; i++)
                    if (a[i] is JsonValue v && v.TryGetValue<string>(out var s)) a[i] = RedactText(s);
                    else Redact(a[i]);
        }
        Redact(node); return node;
    }
    private static string RedactText(string text) => Regex.Replace(text,
        @"\bsk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{20,}|Bearer\s+[^\s""']+|-----BEGIN [^-]*PRIVATE KEY-----[\s\S]*?-----END [^-]*PRIVATE KEY-----",
        "[REDACTED_SECRET]", RegexOptions.IgnoreCase);
    private static string? ErrorField(JsonElement error, string key)
    {
        if (!error.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return text is { Length: > 0 and <= 80 } && Regex.IsMatch(text, "^[a-z][a-z0-9_]*$") ? text : null;
    }
    private sealed class Capture(BenchmarkEvidenceArchive archive, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri;
            if (uri is null || uri.Scheme != "https" || uri.Host != "api.openai.com"
                || uri.AbsolutePath is not ("/v1/responses" or "/v1/responses/input_tokens") || uri.Query.Length != 0)
                throw new BenchmarkException("unsupported_evidence_endpoint");
            var id = Guid.NewGuid(); var binding = archive.Binding();
            var body = request.Content is null ? null : SafeJson(await request.Content.ReadAsStringAsync(token));
            await archive.Save(id, "request", new { version = Version, id, binding, endpoint = uri.AbsolutePath, body });
            var watch = Stopwatch.StartNew();
            HttpResponseMessage response;
            try { response = await base.SendAsync(request, token); }
            catch (Exception e)
            {
                await archive.Save(id, "failure", new { version = Version, id, binding,
                    durationMs = watch.Elapsed.TotalMilliseconds, exceptionType = e.GetType().Name,
                    financialState = "unknown_if_dispatched_no_retry" });
                throw;
            }
            try
            {
                await response.Content.LoadIntoBufferAsync(1_048_576, token);
                var raw = await response.Content.ReadAsStringAsync(token);
                object? safe;
                if (response.IsSuccessStatusCode) safe = SafeJson(raw);
                else
                {
                    string? code = null, type = null;
                    try
                    {
                        using var json = JsonDocument.Parse(raw);
                        if (json.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                        { code = ErrorField(error, "code"); type = ErrorField(error, "type"); }
                    }
                    catch (JsonException) { }
                    safe = new { code, type };
                }
                await archive.Save(id, "response", new { version = Version, id, binding,
                    durationMs = watch.Elapsed.TotalMilliseconds, httpStatus = (int)response.StatusCode,
                    errorBodyOmitted = !response.IsSuccessStatusCode, body = safe });
                return response;
            }
            catch { response.Dispose(); throw; }
        }
    }
}
