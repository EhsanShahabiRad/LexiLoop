using System.Reflection;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static class OpenAiDictionarySchema
{
    internal static JsonObject Create<T>(string stage, string schemaVersion)
    {
        var context = new NullabilityInfoContext();
        var schema = (JsonObject)Build(typeof(T), null, string.Empty, stage, schemaVersion, context, 0);
        var definitions = new JsonObject();
        HoistObjects(schema, definitions);
        if (definitions.Count != 0) schema["$defs"] = definitions;
        return schema;
    }

    private static void HoistObjects(JsonNode node, JsonObject definitions)
    {
        if (node is JsonObject container)
        {
            foreach (var property in container.ToArray())
            {
                if (property.Value is not { } child) continue;
                if (child is JsonObject candidate && candidate["type"]?.ToString() == "object")
                {
                    var name = "object" + definitions.Count;
                    var definition = candidate.DeepClone();
                    definitions.Add(name, definition);
                    container[property.Key] = new JsonObject { ["$ref"] = "#/$defs/" + name };
                    HoistObjects(definition, definitions);
                }
                else HoistObjects(child, definitions);
            }
        }
        else if (node is JsonArray items)
        {
            for (var index = 0; index < items.Count; index++)
            {
                if (items[index] is not { } child) continue;
                if (child is JsonObject candidate && candidate["type"]?.ToString() == "object")
                {
                    var name = "object" + definitions.Count;
                    var definition = candidate.DeepClone();
                    definitions.Add(name, definition);
                    items[index] = new JsonObject { ["$ref"] = "#/$defs/" + name };
                    HoistObjects(definition, definitions);
                }
                else HoistObjects(child, definitions);
            }
        }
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
                "status" => schemaVersion == DictionaryAiCoreQualityContract.SchemaVersion
                    ? ["completed", "uncertain", "refused"] : schemaVersion == DictionaryQueryDiscoveryContract.SchemaVersion
                    ? ["completed", "uncertain", "unsupported_input", "unavailable"] : OpenAiDictionaryPolicy.IsCoverage(schemaVersion)
                    ? ["completed", "invalid_input", "uncertain", "refused"] : stage is "query_resolution" or "sense_inventory"
                    ? ["completed", "not_found", "invalid_input", "uncertain", "refused"]
                    : ["completed", "invalid_input", "uncertain", "refused"],
                "profileVersion" => [DictionaryAiLexicalIdentity.Profile],
                "variantCode" => DictionaryAiLexicalIdentity.Variants.ToArray(),
                "category" => DictionaryCoreCoverageDiagnosticsContract.Categories.ToArray(),
                "verdict" => DictionaryAiCoreQualityContract.Verdicts.ToArray(),
                "reasonCodes" => DictionaryAiCoreQualityContract.Reasons.ToArray(),
                "missingEvidence" => DictionaryCoreCoverageDiagnosticsContract.EvidenceKinds.ToArray(),
                "continuation" => ["more", "exhausted"],
                "inputKind" => ["word", "phrase_or_expression", "sentence_or_free_text", "invalid"],
                "partOfSpeechCode" => OpenAiDictionaryPolicy.PartsOfSpeech,
                "entryKind" => ["word", "phrase", "expression", "abbreviation", "symbol"],
                "matchType" => ["headword", "inflected_form", "reference_translation"],
                "relationType" => ["synonym", "antonym"],
                "assessmentStatus" => OpenAiDictionaryPolicy.IsCoverage(schemaVersion)
                    ? ["assessed", "uncertain"] : stage == "lexical_relations"
                    ? ["assessed", "uncertain"] : ["known", "unknown", "not_applicable"],
                _ => null
            };
            if (values is not null)
            {
                schema["enum"] = new JsonArray(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
            }
        }
        else if (type == typeof(int))
        {
            schema = new() { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = schemaVersion == DictionaryQueryDiscoveryContract.SchemaVersion && name == "pageNumber"
                ? DictionaryQueryCapacity.MaximumPages : 4 };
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
        "summary" => 512,
        "category" or "missingEvidence" or "affectedRefs" or "verdict" or "reasonCodes" => 64,
        "lemma" or "matchedText" => 256,
        "profileVersion" or "variantCode" or "reference" or "schemaVersion" or "stage" or "status" or "reasonCode" or "inputKind"
            or "entryKind" or "partOfSpeechCode" or "matchType" => 64,
        _ when name.EndsWith("Ref", StringComparison.Ordinal) => 64,
        _ => 4096
    };

    private static int ArrayLimit(string name, string stage, string schemaVersion) => name switch
    {
        "candidateAssessments" => 576,
        "reasonCodes" => 6,
        "affectedRefs" => 64,
        "missingEvidence" => 8,
        "candidates" => schemaVersion == DictionaryQueryDiscoveryContract.SchemaVersion ? 4 : 16,
        "newSenses" or "acceptedSenseRefs" or "senseValency" => 64,
        "newTranslations" or "acceptedTranslationRefs" => 512,
        "forms" when stage == "translation_completion" || OpenAiDictionaryPolicy.IsCoverage(schemaVersion) => 32,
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
