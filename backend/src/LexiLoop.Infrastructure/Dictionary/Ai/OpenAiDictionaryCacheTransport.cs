using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static class OpenAiDictionaryCacheTransport
{
    internal static void AddBreakpoint(JsonObject body)
    {
        var instructions = body["instructions"]!.GetValue<string>();
        var input = body["input"]!.GetValue<string>();
        body.Remove("instructions");
        body["input"] = new JsonArray(
            new JsonObject { ["role"] = "developer", ["content"] = new JsonArray(new JsonObject
                { ["type"] = "input_text", ["text"] = instructions,
                  ["prompt_cache_breakpoint"] = new JsonObject { ["mode"] = "explicit", ["ttl"] = "30m" } }) },
            new JsonObject { ["role"] = "user", ["content"] = input });
    }

    internal static DictionaryAiCacheUsage ReadUsage(JsonElement root, bool enabled)
    {
        try
        {
            var usage = root.GetProperty("usage");
            var input = usage.GetProperty("input_tokens").GetInt32();
            var output = usage.GetProperty("output_tokens").GetInt32();
            if (input <= 0 || output < 0 || usage.GetProperty("total_tokens").GetInt32() != checked(input + output)
                || usage.EnumerateObject().Any(p => p.Name is not
                    ("input_tokens" or "output_tokens" or "total_tokens" or "input_tokens_details" or "output_tokens_details")))
                throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
            var read = 0; var written = 0;
            if (usage.TryGetProperty("input_tokens_details", out var details))
            {
                if (details.ValueKind != JsonValueKind.Object || details.EnumerateObject().Any(p => p.Name is not
                    ("cached_tokens" or "cache_write_tokens" or "cache_write_tokens_details")))
                    throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
                if (details.TryGetProperty("cached_tokens", out var cached)) read = cached.GetInt32();
                var totalWrite = details.TryGetProperty("cache_write_tokens", out var total) ? total.GetInt32() : 0;
                if (details.TryGetProperty("cache_write_tokens_details", out var writes))
                {
                    if (writes.ValueKind != JsonValueKind.Object || writes.EnumerateObject().Any(p => p.Name is not
                        ("ttl_30m_tokens" or "ttl_12h_tokens"))) throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
                    if (writes.TryGetProperty("ttl_12h_tokens", out var longWrite) && longWrite.GetInt32() != 0)
                        throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
                    if (writes.TryGetProperty("ttl_30m_tokens", out var shortWrite)) written = shortWrite.GetInt32();
                }
                if (totalWrite < 0 || totalWrite != written) throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
            }
            var cache = new DictionaryAiCacheUsage(read, written);
            cache.Validate(input);
            if (!enabled && !cache.IsEmpty) throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
            if (usage.TryGetProperty("output_tokens_details", out var outDetails)
                && (outDetails.ValueKind != JsonValueKind.Object || outDetails.EnumerateObject().Any(p => p.Name != "reasoning_tokens")))
                throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
            return cache;
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
        }
    }
}
