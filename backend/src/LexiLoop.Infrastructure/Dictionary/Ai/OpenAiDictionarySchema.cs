using System.Reflection;
using LexiLoop.Application.Dictionary.Ai;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static class OpenAiDictionarySchema
{
    internal static JsonObject Create<T>(string stage, string schemaVersion)
    {
        var context = new NullabilityInfoContext();
        return (JsonObject)Build(typeof(T), null, string.Empty, stage, schemaVersion, context, 0);
    }

    private static JsonNode Build(
        Type type, NullabilityInfo? nullable, string name, string stage,
        string schemaVersion, NullabilityInfoContext context, int depth)
    {
        if (depth > 10)
        {
            throw OpenAiDictionaryPolicy.Reject("schema_depth");
        }

        JsonObject schema;
        if (type == typeof(string))
        {
            schema = new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = TextLimit(name) };
            var values = name switch
            {
                "schemaVersion" => new[] { schemaVersion },
                "stage" => [stage],
                "status" => schemaVersion == DictionaryCoreCoverageContract.SchemaVersion
                    ? ["completed", "invalid_input", "uncertain", "refused"] : stage is "query_resolution" or "sense_inventory"
                    ? ["completed", "not_found", "invalid_input", "uncertain", "refused"]
                    : ["completed", "invalid_input", "uncertain", "refused"],
                "inputKind" => ["word", "phrase_or_expression", "sentence_or_free_text", "invalid"],
                "partOfSpeechCode" => OpenAiDictionaryPolicy.PartsOfSpeech,
                "entryKind" => ["word", "phrase", "expression", "abbreviation", "symbol"],
                "matchType" => ["headword", "inflected_form", "reference_translation"],
                "relationType" => ["synonym", "antonym"],
                "assessmentStatus" => schemaVersion == DictionaryCoreCoverageContract.SchemaVersion
                    ? ["assessed", "uncertain"] : stage == "lexical_relations"
                    ? ["assessed", "uncertain"] : ["known", "unknown", "not_applicable"],
                _ => null
            };
            if (values is not null)
            {
                schema["enum"] = new JsonArray(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
            }
        }
        else if (type == typeof(JsonElement))
        {
            schema = new() { ["type"] = "object", ["properties"] = new JsonObject(),
                ["required"] = new JsonArray(), ["additionalProperties"] = false };
        }
        else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            schema = new() { ["type"] = "array", ["minItems"] = 0,
                ["maxItems"] = ArrayLimit(name, stage, schemaVersion),
                ["items"] = Build(type.GenericTypeArguments[0], nullable?.GenericTypeArguments[0],
                    name, stage, schemaVersion, context, depth + 1) };
        }
        else
        {
            var properties = new JsonObject();
            var required = new JsonArray();
            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                var propertyName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                properties[propertyName] = Build(property.PropertyType, context.Create(property),
                    propertyName, stage, schemaVersion, context, depth + 1);
                required.Add(propertyName);
            }

            schema = new() { ["type"] = "object", ["properties"] = properties,
                ["required"] = required, ["additionalProperties"] = false };
        }

        return nullable?.ReadState == NullabilityState.Nullable
            ? new JsonObject { ["anyOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }) }
            : schema;
    }

    private static int TextLimit(string name) => name switch
    {
        "lemma" or "matchedText" => 256,
        "reference" or "schemaVersion" or "stage" or "status" or "reasonCode" or "inputKind"
            or "entryKind" or "partOfSpeechCode" or "matchType" => 64,
        _ when name.EndsWith("Ref", StringComparison.Ordinal) => 64,
        _ => 4096
    };

    private static int ArrayLimit(string name, string stage, string schemaVersion) => name switch
    {
        "candidates" => 16,
        "newSenses" or "acceptedSenseRefs" or "senseValency" => 64,
        "newTranslations" or "acceptedTranslationRefs" => 512,
        "forms" when stage == "translation_completion" || schemaVersion == DictionaryCoreCoverageContract.SchemaVersion => 32,
        "atomicForms" or "acceptedFormRefs" or "newPronunciations" or "acceptedPronunciationRefs" => 256,
        "acceptedGrammarProfileRefs" => 32,
        "classification" or "principalParts" => 5,
        "activeParadigms" or "assessments" => 128,
        "values" or "forms" or "auxiliaries" or "complements" => 8,
        "acceptedRelationRefs" or "additions" => 16,
        "correctionProposals" when stage == "query_resolution" => 0,
        "correctionProposals" => 2048,
        _ => throw OpenAiDictionaryPolicy.Reject("unsupported_schema")
    };
}
