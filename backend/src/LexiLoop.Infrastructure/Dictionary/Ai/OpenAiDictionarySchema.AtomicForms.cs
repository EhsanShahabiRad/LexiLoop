using System.Text.Json.Nodes;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static partial class OpenAiDictionarySchema
{
    private static JsonObject CoreAtomicFormSchema(JsonObject template)
    {
        JsonObject Slot(string? mood, string[]? tenses, string[]? persons, string[]? numbers)
        {
            var branch = (JsonObject)template.DeepClone();
            var properties = branch["properties"]!.AsObject();
            foreach (var (key, values) in new (string, string[]?)[]
            {
                ("mood", mood is null ? null : [mood]), ("tense", tenses),
                ("person", persons), ("number", numbers)
            })
                properties[key] = values is null ? new JsonObject { ["type"] = "null" }
                    : new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray()) };
            return branch;
        }

        return new JsonObject
        {
            ["anyOf"] = new JsonArray(
                Slot(null, null, null, null),
                Slot("indicative", ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"],
                    ["first", "second", "third"], ["singular", "plural"]),
                Slot("subjunctive_i", ["present", "perfect", "future_i", "future_ii"],
                    ["first", "second", "third"], ["singular", "plural"]),
                Slot("subjunctive_ii", ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"],
                    ["first", "second", "third"], ["singular", "plural"]),
                Slot("imperative", ["present"], ["second"], ["singular", "plural"]),
                Slot("imperative", ["present"], ["first"], ["plural"]),
                Slot("imperative", ["present"], ["formal"], null))
        };
    }
}
