using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static class OpenAiDictionaryQualityInput
{
    internal const string Encoding = "candidate-text-refs-null-defaults-v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static string Create(DictionaryAiCoreQualityRequest request)
    {
        var input = JsonSerializer.SerializeToNode(request, request.GetType(), Json)!.AsObject();
        var texts = request.Candidates.Where(item => item.Text.Length >= 12)
            .GroupBy(item => item.Text, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Reference, StringComparer.Ordinal);
        ReplaceText(input["existingData"]);
        RemoveNulls(input);
        input["transportEncoding"] = Encoding;
        return input.ToJsonString(Json);

        void ReplaceText(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                foreach (var (name, value) in obj.ToArray())
                {
                    if (value is JsonValue leaf && leaf.TryGetValue<string>(out var text)
                        && texts.TryGetValue(text, out var reference))
                        obj[name] = new JsonObject { ["candidateText"] = reference };
                    else ReplaceText(value);
                }
            }
            else if (node is JsonArray array)
            {
                for (var index = 0; index < array.Count; index++)
                {
                    if (array[index] is JsonValue leaf && leaf.TryGetValue<string>(out var text)
                        && texts.TryGetValue(text, out var reference))
                        array[index] = new JsonObject { ["candidateText"] = reference };
                    else ReplaceText(array[index]);
                }
            }
        }
    }

    private static void RemoveNulls(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            foreach (var (name, value) in obj.ToArray())
                if (value is null) obj.Remove(name);
                else RemoveNulls(value);
        }
        else if (node is JsonArray array)
            foreach (var value in array) RemoveNulls(value);
    }
}
