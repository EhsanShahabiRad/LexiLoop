using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryProvider
{
    private string Payload(JsonElement root, string expectedModel)
    {
        ValidateModel(root, expectedModel);
        if (JsonString(root, "status") != "completed"
            || root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null
            || root.TryGetProperty("incomplete_details", out var incomplete) && incomplete.ValueKind != JsonValueKind.Null
            || !root.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
            throw ResponseFailure(root, "incomplete_provider_response");

        JsonElement message = default;
        var commentarySeen = false;
        var explicitFinal = false;
        foreach (var item in output.EnumerateArray())
        {
            switch (JsonString(item, "type"))
            {
                case "reasoning":
                    if (item.TryGetProperty("status", out var reasoningStatus) && reasoningStatus.ValueKind != JsonValueKind.Null
                        && (reasoningStatus.ValueKind != JsonValueKind.String || reasoningStatus.GetString() != "completed"))
                        throw ResponseFailure(root, "unexpected_provider_output");
                    break; // Non-answer metadata; never concatenate it with dictionary JSON.
                case "message":
                    if (JsonString(item, "role") != "assistant" || JsonString(item, "status") != "completed")
                        throw ResponseFailure(root, "unexpected_provider_output");
                    var phase = JsonString(item, "phase");
                    if (item.TryGetProperty("phase", out var phaseValue) && phaseValue.ValueKind != JsonValueKind.Null
                        && (phaseValue.ValueKind != JsonValueKind.String || phase is not ("commentary" or "final_answer")))
                        throw ResponseFailure(root, "unexpected_provider_output");
                    if (phase == "commentary")
                    {
                        if (!item.TryGetProperty("content", out var progress) || progress.ValueKind != JsonValueKind.Array
                            || progress.GetArrayLength() == 0 || progress.EnumerateArray().Any(part =>
                                JsonString(part, "type") != "output_text" || JsonString(part, "text") is null))
                            throw ResponseFailure(root, "provider_refusal");
                        commentarySeen = true;
                        break;
                    }
                    if (message.ValueKind != JsonValueKind.Undefined)
                        throw ResponseFailure(root, "incomplete_provider_response");
                    message = item;
                    explicitFinal = phase == "final_answer";
                    break;
                default:
                    throw ResponseFailure(root, "unexpected_provider_output");
            }
        }
        if (message.ValueKind == JsonValueKind.Undefined || commentarySeen && !explicitFinal)
            throw ResponseFailure(root, "incomplete_provider_response");
        if (JsonString(message, "role") != "assistant" || JsonString(message, "status") != "completed")
            throw ResponseFailure(root, "unexpected_provider_output");
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array
            || content.GetArrayLength() != 1 || JsonString(content[0], "type") != "output_text")
            throw ResponseFailure(root, "provider_refusal");
        return JsonString(content[0], "text") ?? throw ResponseFailure(root, "invalid_provider_response");
    }

    private static string? JsonString(JsonElement item, string property) => item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DictionaryAiProviderException ResponseFailure(JsonElement root, string code)
    {
        var exception = OpenAiDictionaryPolicy.Reject(code);
        // Only fixed vocabulary and counts: never provider text, IDs, refusal/error messages or reasoning content.
        var status = JsonString(root, "status");
        exception.Data["ProviderStatus"] = status is "completed" or "incomplete" or "failed" or "cancelled" or "queued" or "in_progress" ? status : "unknown";
        var reason = root.TryGetProperty("incomplete_details", out var details) ? JsonString(details, "reason") : null;
        exception.Data["IncompleteReason"] = reason is "max_output_tokens" or "content_filter" ? reason : reason is null ? "none" : "unknown";
        if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
        {
            exception.Data["OutputItemCount"] = output.GetArrayLength();
            exception.Data["OutputKinds"] = string.Join(",", output.EnumerateArray().Take(8).Select(item => JsonString(item, "type") switch
            { "message" => "message", "reasoning" => "reasoning", "function_call" => "function_call", _ => "other" }));
            exception.Data["OutputPhases"] = string.Join(",", output.EnumerateArray().Take(8)
                .Where(item => JsonString(item, "type") == "message").Select(item =>
                    !item.TryGetProperty("phase", out var phase) || phase.ValueKind == JsonValueKind.Null ? "unspecified"
                        : JsonString(item, "phase") switch { "commentary" => "commentary", "final_answer" => "final_answer", _ => "unknown" }));
        }
        else { exception.Data["OutputItemCount"] = -1; exception.Data["OutputKinds"] = "missing"; }
        return exception;
    }
}
